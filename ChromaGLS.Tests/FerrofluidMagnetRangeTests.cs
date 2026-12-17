using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace ChromaGLS.Tests;

[TestFixture]
internal sealed class FerrofluidMagnetRangeTests
{
    private static readonly Type EnvironmentType = GetPluginType("ChromaGLS.Settings.FerrofluidEnvironmentObjects");
    private static readonly Type DeformationType = GetPluginType("ChromaGLS.Settings.FerrofluidPrimitiveDeformation");
    private static readonly Type ConfigType = GetPluginType("ChromaGLS.Settings.Config");
    private static readonly Type ShapeType = GetPluginType("ChromaGLS.Settings.FerrofluidSurfaceShape");
    private const float SourceWorldScale = 0.55f / 0.9f;

    [Test]
    public void PointerMissCutoffReachesPastHalfAMeter()
    {
        float outer = 0.90f * SourceWorldScale;
        Assert.That(outer, Is.GreaterThan(0.5f), "the miss band must reach well past the old 0.214 m cutoff");
        Assert.That(PointerStrength(0f, outer), Is.EqualTo(0f), "exactly at the outer miss band the strength is zero");
        Assert.That(PointerStrength(0f, outer + 0.05f), Is.EqualTo(0f), "beyond the outer miss band the strength stays zero");
        Assert.That(PointerStrength(0f, 0.6f), Is.EqualTo(0f), "the legacy far-miss distance stays fully cut off");
    }

    [Test]
    public void PointerMissStrengthIsTinyNearOuterEdgeAndFullAtCenter()
    {
        float nearOuter = PointerStrength(0f, 0.45f);
        Assert.That(nearOuter, Is.GreaterThan(0f), "the ramp must be nonzero inside the outer band");
        Assert.That(nearOuter, Is.LessThan(0.02f), "the ramp enters imperceptibly small near the outer edge");
        Assert.That(PointerStrength(0f, 0f), Is.EqualTo(1f).Within(0.0001f), "a dead-on ray keeps full close-range strength");
    }

    [Test]
    public void PointerMissStrengthRampsSmoothlyWithoutSnap()
    {
        float previous = 0f;
        float largestStep = 0f;
        for (float miss = 0.55f; miss >= 0f; miss -= 0.01f)
        {
            float strength = PointerStrength(0f, miss);
            Assert.That(strength, Is.GreaterThanOrEqualTo(previous - 0.000001f), $"strength must not decrease approaching at miss {miss:F2}");
            largestStep = Mathf.Max(largestStep, strength - previous);
            previous = strength;
        }

        Assert.That(largestStep, Is.LessThan(0.04f), $"no single centimeter of pointer motion may snap the strength, worst step {largestStep:F4}");
    }

    [Test]
    public void HandCutoffReachesNearlyOneMeter()
    {
        float outer = 1.60f * SourceWorldScale;
        Assert.That(outer, Is.GreaterThan(0.9f), "the hand range must roughly double the old 0.446 m snap radius");
        Assert.That(HandStrength(outer), Is.EqualTo(0f), "exactly at the outer range the strength is zero");
        Assert.That(HandStrength(outer + 0.05f), Is.EqualTo(0f), "beyond the outer range the strength stays zero");
    }

    [Test]
    public void HandStrengthIsTinyNearOuterEdgeAndFullAtSurface()
    {
        float nearOuter = HandStrength(0.80f);
        Assert.That(nearOuter, Is.GreaterThan(0f), "the hand ramp must be nonzero inside the outer range");
        Assert.That(nearOuter, Is.LessThan(0.02f), "the hand ramp enters imperceptibly small near the outer edge");
        Assert.That(HandStrength(0f), Is.EqualTo(1f).Within(0.0001f), "a hand touching the surface keeps full strength");
    }

    [Test]
    public void HandStrengthRampsSmoothlyWithoutSnap()
    {
        float previous = 0f;
        float largestStep = 0f;
        for (float distance = 0.98f; distance >= 0f; distance -= 0.01f)
        {
            float strength = HandStrength(distance);
            Assert.That(strength, Is.GreaterThanOrEqualTo(previous - 0.000001f), $"strength must not decrease approaching at distance {distance:F2}");
            largestStep = Mathf.Max(largestStep, strength - previous);
            previous = strength;
        }

        Assert.That(largestStep, Is.LessThan(0.025f), $"no single centimeter of hand motion may snap the strength, worst step {largestStep:F4}");
    }

    [Test]
    public void NearestSurfaceSphereProjectsRadiallyAndDetectsInside()
    {
        (Vector3 surface, Vector3 normal, bool inside) = NearestSurface(2, new Vector3(0f, 1f, 0f));
        Assert.That(inside, Is.False);
        AssertVector3(surface, new Vector3(0f, 0.5f, 0f), 0.0001f, "sphere surface projection");
        AssertVector3(normal, Vector3.up, 0.0001f, "sphere normal");

        (_, _, bool insidePoint) = NearestSurface(2, new Vector3(0.1f, 0.2f, 0f));
        Assert.That(insidePoint, Is.True, "a point within the half-unit radius is inside the sphere");

        (Vector3 cornerSurface, Vector3 cornerNormal, _) = NearestSurface(2, new Vector3(1f, 1f, 0f).normalized);
        Assert.That(cornerSurface.magnitude, Is.EqualTo(0.5f).Within(0.0001f), "sphere projection stays on the surface");
        Assert.That(Vector3.Dot(cornerNormal, new Vector3(1f, 1f, 0f).normalized), Is.GreaterThan(0.999f));
    }

    [Test]
    public void NearestSurfaceCubeProjectsOntoFlatFaceBelowHand()
    {
        (Vector3 surface, Vector3 normal, bool inside) = NearestSurface(1, new Vector3(0.1f, 0.8f, 0.05f));
        Assert.That(inside, Is.False);
        Assert.That(surface.y, Is.EqualTo(0.5f).Within(0.02f), "a hand above the top face projects onto the top face");
        Assert.That(normal.y, Is.GreaterThan(0.9f), "the top face normal points up");
        Assert.That(Mathf.Abs(surface.x - 0.1f), Is.LessThan(0.15f), "the projection lands near the hand's lateral position");
    }

    [Test]
    public void NearestSurfaceCubeHandlesCornersAndInside()
    {
        (_, _, bool insideCenter) = NearestSurface(1, new Vector3(0f, 0.1f, 0f));
        Assert.That(insideCenter, Is.True, "the cube center is inside");

        (Vector3 surface, Vector3 normal, bool insideCorner) = NearestSurface(1, new Vector3(2f, 2f, 2f));
        Assert.That(insideCorner, Is.False);
        Assert.That(surface.magnitude, Is.LessThan(0.9f), "the corner projection stays on the rounded cube");
        Assert.That(Vector3.Dot(normal, new Vector3(1f, 1f, 1f).normalized), Is.GreaterThan(0.9f), "the corner normal points towards the corner");
    }

    [Test]
    public void NearestSurfaceCubeSweepsContinuouslyAcrossEdge()
    {
        Vector3 previous = NearestSurface(1, new Vector3(0f, 0.8f, 0f)).surface;
        float largestJump = 0f;
        for (float x = 0.05f; x <= 0.6f; x += 0.02f)
        {
            Vector3 surface = NearestSurface(1, new Vector3(x, 0.8f, 0f)).surface;
            largestJump = Mathf.Max(largestJump, Vector3.Distance(surface, previous));
            previous = surface;
        }

        Assert.That(largestJump, Is.LessThan(0.08f), $"sweeping across the face edge must not jump the anchor, worst {largestJump:F4}");
    }

    [Test]
    public void SpikeTiltIsTinyAtTheOldSnapPoint()
    {
        (object settings, object sphere, Vector4 site, Vector3 magnet) = CreateDeformationFixture();
        float lowTilt = SpikeTiltDegrees(settings, sphere, site, magnet, 0.002f);
        float snapTilt = SpikeTiltDegrees(settings, sphere, site, magnet, 0.02f);
        Assert.That(lowTilt, Is.LessThan(0.2f), $"strength 0.002 must barely lean the spike, got {lowTilt:F3} degrees");
        Assert.That(snapTilt, Is.LessThan(2f), $"strength 0.02 must still lean gently, got {snapTilt:F3} degrees");
        Assert.That(snapTilt, Is.GreaterThan(lowTilt), "tilt still grows with strength");
    }

    [Test]
    public void SpikeTiltAndHeightRampSmoothlyAcrossPointerMissSweep()
    {
        (object settings, object sphere, Vector4 site, Vector3 magnet) = CreateDeformationFixture();
        float previousTilt = -1f;
        float previousHeight = -1f;
        float largestTiltStep = 0f;
        float largestHeightStep = 0f;
        for (float miss = 0.55f; miss >= 0f; miss -= 0.02f)
        {
            float strength = PointerStrength(0.1f, miss);
            (float tilt, float height) = SpikeTiltAndHeight(settings, sphere, site, magnet, strength);
            if (previousTilt >= 0f)
            {
                Assert.That(tilt, Is.GreaterThanOrEqualTo(previousTilt - 0.0001f), $"tilt must not decrease approaching at miss {miss:F2}");
                Assert.That(height, Is.GreaterThanOrEqualTo(previousHeight - 0.0001f), $"height must not decrease approaching at miss {miss:F2}");
                largestTiltStep = Mathf.Max(largestTiltStep, tilt - previousTilt);
                largestHeightStep = Mathf.Max(largestHeightStep, height - previousHeight);
            }

            previousTilt = tilt;
            previousHeight = height;
        }

        Assert.That(previousTilt, Is.GreaterThan(5f), "a dead-on close pointer must still tilt spikes strongly");
        Assert.That(largestTiltStep, Is.LessThan(2f), $"no 2 cm pointer step may snap the tilt, worst {largestTiltStep:F3} degrees");
        Assert.That(largestHeightStep, Is.LessThan(0.05f), $"no 2 cm pointer step may snap the height, worst {largestHeightStep:F4}");
    }

    [Test]
    public void SpikeTiltAndHeightRampSmoothlyAcrossHandDistanceSweep()
    {
        (object settings, object sphere, Vector4 site, Vector3 magnet) = CreateDeformationFixture();
        float previousTilt = -1f;
        float largestTiltStep = 0f;
        float largestHeightStep = 0f;
        float previousHeight = -1f;
        for (float distance = 0.98f; distance >= 0f; distance -= 0.02f)
        {
            float strength = HandStrength(distance);
            (float tilt, float height) = SpikeTiltAndHeight(settings, sphere, site, magnet, strength);
            if (previousTilt >= 0f)
            {
                Assert.That(tilt, Is.GreaterThanOrEqualTo(previousTilt - 0.0001f), $"tilt must not decrease approaching at distance {distance:F2}");
                largestTiltStep = Mathf.Max(largestTiltStep, tilt - previousTilt);
                largestHeightStep = Mathf.Max(largestHeightStep, height - previousHeight);
            }

            previousTilt = tilt;
            previousHeight = height;
        }

        Assert.That(previousTilt, Is.GreaterThan(5f), "a hand at the surface must still tilt spikes strongly");
        Assert.That(largestTiltStep, Is.LessThan(1.5f), $"no 2 cm hand step may snap the tilt, worst {largestTiltStep:F3} degrees");
        Assert.That(largestHeightStep, Is.LessThan(0.05f), $"no 2 cm hand step may snap the height, worst {largestHeightStep:F4}");
    }

    private static float PointerStrength(float surfaceDistance, float missDistance)
    {
        MethodInfo method = EnvironmentType.GetMethod("EvaluatePrimitiveTargetStrength", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new AssertionException("Missing EvaluatePrimitiveTargetStrength");
        return (float)method.Invoke(null, [surfaceDistance, missDistance, SourceWorldScale])!;
    }

    private static float HandStrength(float distance)
    {
        MethodInfo method = EnvironmentType.GetMethod("EvaluatePrimitiveHandStrength", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new AssertionException("Missing EvaluatePrimitiveHandStrength");
        return (float)method.Invoke(null, [distance, SourceWorldScale])!;
    }

    private static (Vector3 surface, Vector3 normal, bool inside) NearestSurface(int shapeValue, Vector3 localPoint)
    {
        MethodInfo method = EnvironmentType.GetMethod("EvaluatePrimitiveNearestSurface", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new AssertionException("Missing EvaluatePrimitiveNearestSurface");
        object shape = Enum.ToObject(ShapeType, shapeValue);
        object[] arguments = [shape, localPoint, 0.35f, 0f, Vector3.zero, Vector3.zero, false];
        method.Invoke(null, arguments);
        return ((Vector3)arguments[4], (Vector3)arguments[5], (bool)arguments[6]);
    }

    // A sphere site straight up with the magnet pulled sideways and slightly above the surface,
    // mirroring a pointer or hand hovering near the primitive.
    private static (object settings, object sphere, Vector4 site, Vector3 magnet) CreateDeformationFixture()
    {
        object config = Activator.CreateInstance(ConfigType, nonPublic: true)!;
        object sphere = Enum.ToObject(ShapeType, 2);
        object settings = DeformationType
            .GetMethod("EvaluateSettings", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, [sphere, config, 1f])!;
        Vector4 site = new(0f, 0.5f, 0f, 0.02f);
        Vector3 magnet = new(0.25f, 0.75f, 0f);
        return (settings, sphere, site, magnet);
    }

    private static float SpikeTiltDegrees(object settings, object sphere, Vector4 site, Vector3 magnet, float strength)
        => SpikeTiltAndHeight(settings, sphere, site, magnet, strength).tilt;

    private static (float tilt, float height) SpikeTiltAndHeight(object settings, object sphere, Vector4 site, Vector3 magnet, float strength)
    {
        MethodInfo method = DeformationType
            .GetMethods(BindingFlags.Static | BindingFlags.NonPublic)
            .First(m => m.Name == "EvaluateSiteDeformation");
        object[] arguments = [settings, sphere, site, magnet, strength, 0f, 1f];
        Vector4 direction = (Vector4)method.Invoke(null, arguments)!;
        Vector3 axis = new(direction.x, direction.y, direction.z);
        float tilt = Vector3.Angle(axis, Vector3.up);
        return (tilt, direction.w);
    }

    private static void AssertVector3(Vector3 actual, Vector3 expected, float tolerance, string message)
    {
        Assert.That(actual.x, Is.EqualTo(expected.x).Within(tolerance), message);
        Assert.That(actual.y, Is.EqualTo(expected.y).Within(tolerance), message);
        Assert.That(actual.z, Is.EqualTo(expected.z).Within(tolerance), message);
    }

    private static Type GetPluginType(string typeName)
        => Assembly.Load("ChromaGLS").GetType(typeName, throwOnError: false)
            ?? throw new AssertionException($"Missing plugin type: {typeName}");
}

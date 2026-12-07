using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace ChromaGLS.Tests;

[TestFixture]
internal sealed class FerrofluidInertialResponseTests
{
    [Test]
    public void LinearAccelerationLoadsOppositeNormalsWithOppositeSigns()
    {
        object settings = CreateSettings(0.48f);
        Vector3 linearA = new(8f, 0f, 0f);

        // A body accelerating along +X loads the leading-face normal inward and the
        // trailing-face normal outward, symmetric about the center.
        Assert.That(
            InertialLoad(settings, Sphere, new Vector3(0.5f, 0f, 0f), Vector3.zero, linearA, Vector3.zero, Vector3.zero),
            Is.EqualTo(-8f).Within(0.0001f),
            "the leading face sees inward load");
        Assert.That(
            InertialLoad(settings, Sphere, new Vector3(-0.5f, 0f, 0f), Vector3.zero, linearA, Vector3.zero, Vector3.zero),
            Is.EqualTo(8f).Within(0.0001f),
            "the trailing face sees outward load");
        Assert.That(
            InertialLoad(settings, Sphere, new Vector3(0f, 0.5f, 0f), Vector3.zero, linearA, Vector3.zero, Vector3.zero),
            Is.EqualTo(0f).Within(0.0001f),
            "a normal perpendicular to the acceleration sees no load");
    }

    [Test]
    public void SpinCentrifugalLoadAndRelativeFlowCancelConsistently()
    {
        object settings = CreateSettings(0.48f);
        Vector3 omega = new(0f, 4f, 0f);
        Vector3 equator = new(0.5f, 0f, 0f);

        // Centrifugal load is symmetric about the spin axis and vanishes at the pole.
        Assert.That(
            InertialLoad(settings, Sphere, equator, Vector3.zero, Vector3.zero, omega, Vector3.zero),
            Is.EqualTo(8f).Within(0.0001f));
        Assert.That(
            InertialLoad(settings, Sphere, equator, Vector3.zero, Vector3.zero, -omega, Vector3.zero),
            Is.EqualTo(8f).Within(0.0001f));
        Assert.That(
            InertialLoad(settings, Sphere, new Vector3(0f, 0.5f, 0f), Vector3.zero, Vector3.zero, omega, Vector3.zero),
            Is.EqualTo(0f).Within(0.0001f));

        // World-stationary fluid moves opposite the body's surface velocity: the Coriolis
        // and curvature terms must cancel the centrifugal load instead of counting it twice.
        Vector3 riding = -Vector3.Cross(omega, equator);
        Assert.That(
            InertialLoad(settings, Sphere, equator, riding, Vector3.zero, omega, Vector3.zero),
            Is.EqualTo(0f).Within(0.0001f),
            "fluid stationary in the world sees no centrifugal load");
        Vector3 dragging = Vector3.Cross(omega, equator);
        Assert.That(
            InertialLoad(settings, Sphere, equator, dragging, Vector3.zero, omega, Vector3.zero),
            Is.EqualTo(32f).Within(0.0001f),
            "relative flow along the body's rotation increases its world speed");

        // Pure relative flow on a stationary body loads through surface curvature alone.
        Assert.That(
            InertialLoad(settings, Sphere, equator, Vector3.up, Vector3.zero, Vector3.zero, Vector3.zero),
            Is.EqualTo(2f).Within(0.0001f),
            "v-squared-over-r at the radius-0.5 surface");
    }

    [Test]
    public void FlatCubeFaceAndSuperquadricCurvatureShapeTheLoad()
    {
        object settings = CreateSettings(0f);
        Vector3 face = new(0.5f, 0f, 0f);

        // The face center has zero curvature along either face tangent.
        Assert.That(
            InertialLoad(settings, Cube, face, Vector3.up, Vector3.zero, Vector3.zero, Vector3.zero),
            Is.EqualTo(0f).Within(0.0001f));

        // On a rounded-edge point whose normal is not parallel to the radius, angular
        // acceleration still loads the normal directionally.
        Vector3 position = SurfacePosition(Cube, new Vector3(1f, 0.5f, 0f), 0f);
        Vector3 alpha = new(0f, 0f, 2f);
        Assert.That(
            InertialLoad(settings, Cube, position, Vector3.zero, Vector3.zero, Vector3.zero, alpha),
            Is.GreaterThan(0.0001f),
            "positive angular acceleration pushes outward where n is not parallel to r");
        Assert.That(
            InertialLoad(settings, Cube, position, Vector3.zero, Vector3.zero, Vector3.zero, -alpha),
            Is.LessThan(-0.0001f),
            "reversing the angular acceleration reverses the load sign exactly");
    }

    [Test]
    public void InertialHeightHasProgressiveExtensionAndNoMagneticCeilingPlateau()
    {
        object settings = CreateSettings(0.48f);

        Assert.That(InertialTarget(settings, 0.44f, 3.99f), Is.EqualTo(0.4424997f).Within(0.000001f));
        Assert.That(InertialTarget(settings, 0.44f, -3.99f), Is.EqualTo(0.415f).Within(0.000001f));
        Assert.That(InertialTarget(settings, 0.44f, 0f), Is.EqualTo(0.44f).Within(0.0001f), "no load keeps the magnetic baseline");

        float small = InertialTarget(settings, 0.44f, 100f) - 0.44f;
        float doubled = InertialTarget(settings, 0.44f, 200f) - 0.44f;
        Assert.That(doubled, Is.GreaterThan(small));
        Assert.That(doubled, Is.LessThan(small * 2f), "extension becomes progressively harder");

        float high = InertialTarget(settings, 0.44f, 100000f);
        Assert.That(high, Is.GreaterThan(1.37f), "the magnetic target ceiling must not flatten inertial height differences");
        Assert.That(InertialTarget(settings, 0.44f, 110000f), Is.GreaterThan(high));
        Assert.That(InertialTarget(settings, 0.44f, -100000f), Is.EqualTo(0.03f).Within(0.0001f));

        object stiff = CreateSettings(0.48f, springStrength: 500f);
        Assert.That(InertialTarget(stiff, 0.44f, -3.99f), Is.EqualTo(0.4275f).Within(0.000001f));
    }

    [Test]
    public void ThirtyRpsSphereHeightsIncreaseFromPoleToEquatorInBothDirections()
    {
        object settings = CreateSettings(0.48f);
        foreach (float sign in new[] { -1f, 1f })
        {
            Vector3 omega = Vector3.up * (sign * 30f * 2f * Mathf.PI);
            float pole = InertialLoad(settings, Sphere, Vector3.up * 0.5f, Vector3.zero, Vector3.zero, omega, Vector3.zero);
            float middle = InertialLoad(settings, Sphere, new Vector3(0.3f, 0.4f, 0f), Vector3.zero, Vector3.zero, omega, Vector3.zero);
            float equator = InertialLoad(settings, Sphere, Vector3.right * 0.5f, Vector3.zero, Vector3.zero, omega, Vector3.zero);
            float poleHeight = InertialTarget(settings, 0.44f, pole);
            float middleHeight = InertialTarget(settings, 0.44f, middle);
            float equatorHeight = InertialTarget(settings, 0.44f, equator);
            Assert.That(poleHeight, Is.EqualTo(0.44f).Within(0.000001f));
            Assert.That(middleHeight, Is.GreaterThan(poleHeight + 0.02f));
            Assert.That(equatorHeight, Is.GreaterThan(middleHeight + 0.02f));
        }
    }

    [Test]
    public void GravityBiasVanishesInFreefallAndImpactLoadsOppositeFaces()
    {
        object settings = CreateSettings(0.48f);
        Type physics = Assembly.Load("ChromaGLS").GetType("ChromaGLS.Settings.FerrofluidGrabPhysics", true)!;
        float gravityMagnitude = (float)physics.GetField("GravityMagnitude", BindingFlags.Static | BindingFlags.NonPublic)!.GetRawConstantValue()!;
        Vector3 gravity = Vector3.down * gravityMagnitude;
        Vector3 top = Vector3.up * 0.5f;
        Vector3 bottom = -top;
        float Load(Vector3 point, Vector3 bodyAcceleration) => InertialLoad(
            settings, Cube, point, Vector3.zero, FluidAcceleration(bodyAcceleration), Vector3.zero, Vector3.zero);

        Assert.That(InertialTarget(settings, 0.44f, Load(top, Vector3.zero)), Is.InRange(0.39f, 0.44f));
        Assert.That(InertialTarget(settings, 0.44f, Load(bottom, Vector3.zero)), Is.GreaterThan(0.44f));
        Assert.That(Load(top, gravity), Is.EqualTo(0f).Within(0.00001f));
        Assert.That(Load(bottom, gravity), Is.EqualTo(0f).Within(0.00001f));
        Assert.That(Load(top, Vector3.up * 1000f), Is.LessThan(-1000f));
        Assert.That(Load(bottom, Vector3.up * 1000f), Is.GreaterThan(1000f));
    }

    [Test]
    public void InertialSpringAllowsImpactCompressionWhilePreservingMagneticSpring()
    {
        object settings = CreateSettings(0.48f);
        Vector4 state = new(0.44f, 0f, 0f, 0f);
        Vector4 impact = PrimitiveSpring(settings, state, 0.44f, -1000f, 1000f / 120f);
        Assert.That(impact.x, Is.InRange(0.03f, 0.30f));
        Assert.That(impact.x - impact.z, Is.EqualTo(0.44f).Within(0.00001f), "inertial compression does not retune the magnetic equilibrium");
        Assert.That(impact.w, Is.LessThan(0f));

        Vector4 neutral = PrimitiveSpring(settings, state, 0.44f, 0f, 1000f / 120f);
        Assert.That(neutral, Is.EqualTo(state));
        Vector4 magnetic = PrimitiveSpring(settings, state, 0.6f, 0f, 1000f / 120f);
        float oldMagneticVelocity = (0.6f - 0.44f) * 250f / 120f;
        Assert.That(magnetic.x, Is.EqualTo(0.44f + oldMagneticVelocity / 120f).Within(0.000001f));
        Assert.That(magnetic.y, Is.EqualTo(oldMagneticVelocity).Within(0.000001f));
        Assert.That(magnetic.z, Is.EqualTo(0f));
        Assert.That(magnetic.w, Is.EqualTo(0f));

        Vector4 rest = state;
        for (int step = 0; step < 240; step++)
            rest = PrimitiveSpring(settings, rest, 0.44f, -FluidAcceleration(Vector3.zero).y, 1000f / 120f);

        Assert.That(rest.x, Is.InRange(0.39f, 0.44f));
        for (int step = 0; step < 240; step++)
            rest = PrimitiveSpring(settings, rest, 0.44f, 0f, 1000f / 120f);

        Assert.That(rest.x, Is.EqualTo(0.44f).Within(0.0001f));
    }

    private static Vector4 PrimitiveSpring(
        object settings,
        Vector4 state,
        float magneticTarget,
        float normalAcceleration,
        float deltaTimeMilliseconds)
    {
        MethodInfo method = DeformationType.GetMethod("StepPrimitiveSpring", BindingFlags.Static | BindingFlags.NonPublic)!;
        return (Vector4)method.Invoke(null, [settings, state, magneticTarget, normalAcceleration, deltaTimeMilliseconds])!;
    }

    private static object Sphere => Enum.ToObject(ShapeType, 2);

    private static object Cube => Enum.ToObject(ShapeType, 1);

    private static Type ShapeType => PluginAssembly.GetType("ChromaGLS.Settings.FerrofluidSurfaceShape", true)!;

    private static Type DeformationType => PluginAssembly.GetType("ChromaGLS.Settings.FerrofluidPrimitiveDeformation", true)!;

    private static Assembly PluginAssembly => Assembly.Load("ChromaGLS");

    private static object CreateSettings(float roundness, float springStrength = 250f)
    {
        Type settingsType = PluginAssembly.GetType("ChromaGLS.Settings.FerrofluidPrimitiveDeformation+DeformationSettings", true)!;
        object settings = Activator.CreateInstance(settingsType)!;
        BindingFlags inst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        settingsType.GetField("Roundness", inst)!.SetValue(settings, roundness);
        settingsType.GetField("FluidHeightScale", inst)!.SetValue(settings, 0.42f);
        settingsType.GetField("SpringStrength", inst)!.SetValue(settings, springStrength);
        settingsType.GetField("MaximumHeight", inst)!.SetValue(settings, 1.37f);
        return settings;
    }

    private static float InertialLoad(
        object settings,
        object shape,
        Vector3 position,
        Vector3 relativeVelocity,
        Vector3 linearAcceleration,
        Vector3 angularVelocity,
        Vector3 angularAcceleration)
    {
        MethodInfo method = DeformationType.GetMethod("EvaluateNormalInertialAcceleration", BindingFlags.Static | BindingFlags.NonPublic)!;
        return (float)method.Invoke(
            null,
            [settings, shape, position, relativeVelocity, linearAcceleration, angularVelocity, angularAcceleration])!;
    }

    private static float InertialTarget(object settings, float magneticTarget, float normalAcceleration)
    {
        MethodInfo method = DeformationType.GetMethod("EvaluateInertialHeightTarget", BindingFlags.Static | BindingFlags.NonPublic)!;
        return (float)method.Invoke(null, [settings, magneticTarget, normalAcceleration])!;
    }

    private static Vector3 FluidAcceleration(Vector3 bodyAcceleration)
    {
        MethodInfo method = PluginAssembly.GetType("ChromaGLS.Settings.FerrofluidGpuSimulation", true)!
            .GetMethod("EvaluatePrimitiveFluidAcceleration", BindingFlags.Static | BindingFlags.NonPublic)!;
        return (Vector3)method.Invoke(null, [bodyAcceleration])!;
    }

    private static Vector3 SurfacePosition(object shape, Vector3 direction, float roundness)
    {
        MethodInfo method = PluginAssembly
            .GetType("ChromaGLS.Settings.FerrofluidEnvironmentObjects", true)!
            .GetMethod("EvaluateSurfacePositionAndNormal", BindingFlags.Static | BindingFlags.NonPublic)!;
        object[] args = [shape, direction, roundness, null!, null!];
        method.Invoke(null, args);
        return (Vector3)args[3]!;
    }
}

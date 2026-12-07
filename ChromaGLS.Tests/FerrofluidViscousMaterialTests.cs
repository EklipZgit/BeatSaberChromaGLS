using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace ChromaGLS.Tests;

[TestFixture]
internal sealed class FerrofluidViscousMaterialTests
{
    private static readonly Type DeformationType = Assembly.Load("ChromaGLS")
        .GetType("ChromaGLS.Settings.FerrofluidPrimitiveDeformation", true)!;

    [Test]
    public void InwardLoadIsMuchSofterThanOutwardExtension()
    {
        object settings = CreateSettings();
        float inward = Target(settings, -3.99f);
        float outward = Target(settings, 3.99f);

        Assert.That(inward, Is.EqualTo(0.415f).Within(0.000001f));
        Assert.That(outward, Is.EqualTo(0.4424997f).Within(0.000001f));
        Assert.That(0.44f - inward, Is.GreaterThan((outward - 0.44f) * 8f));
    }

    [Test]
    public void CompressedSpikesRecoverViscouslyInsteadOfSnappingBack()
    {
        object settings = CreateSettings();
        Vector4 state = new(0.03f, 0f, -0.41f, 0f);
        for (int step = 0; step < 12; step++)
            state = Step(settings, state, 0f);

        Assert.That(state.x, Is.InRange(0.03f, 0.22f), "compression remains visible after 100 ms");
        for (int step = 12; step < 360; step++)
            state = Step(settings, state, 0f);

        Assert.That(state.x, Is.EqualTo(0.44f).Within(0.01f), "viscosity slows recovery but does not pin the height");
        Assert.That(state.x - state.z, Is.EqualTo(0.44f).Within(0.00001f));
    }

    [Test]
    public void SmallOutwardLoadsDoNotBypassViscousRecoveryFromCompression()
    {
        object settings = CreateSettings();
        Vector4 state = new(0.03f, 0f, -0.41f, 0f);
        for (int step = 0; step < 12; step++)
            state = Step(settings, state, 0.01f);

        Assert.That(state.x, Is.InRange(0.03f, 0.22f),
            "small outward loads during recovery must not turn the material back into an undamped spring");
    }

    [Test]
    public void InwardImpactCanRapidlyFlattenAnAlreadyExtendedSpike()
    {
        object settings = CreateSettings();
        Vector4 state = new(0.74f, 0f, 0.3f, 0f);
        state = Step(settings, state, -2000f);
        state = Step(settings, state, -2000f);

        Assert.That(state.x, Is.InRange(0.029f, 0.15f),
            "viscous recovery must not resist a force-driven inward impact");
        Assert.That(state.x - state.z, Is.EqualTo(0.44f).Within(0.00001f));
    }

    [Test]
    public void StrongOutwardLoadStillRespondsWithoutARecoveryDelay()
    {
        object settings = CreateSettings();
        Vector4 state = new(0.44f, 0f, 0f, 0f);
        state = Step(settings, state, 2000f);
        state = Step(settings, state, 2000f);

        Assert.That(state.x, Is.GreaterThan(0.6f),
            "return viscosity must not damp the initial outward load");
    }

    [Test]
    public void WeakGravityResponsePreservesFreefallAndDirectionalImpulses()
    {
        Type simulation = DeformationType.Assembly.GetType("ChromaGLS.Settings.FerrofluidGpuSimulation", true)!;
        MethodInfo method = simulation.GetMethod("EvaluatePrimitiveFluidAcceleration", BindingFlags.Static | BindingFlags.NonPublic)!;
        Vector3 Evaluate(Vector3 acceleration) => (Vector3)method.Invoke(null, [acceleration])!;
        Type physics = Assembly.Load("ChromaGLS").GetType("ChromaGLS.Settings.FerrofluidGrabPhysics", true)!;
        float gravityMagnitude = (float)physics.GetField("GravityMagnitude", BindingFlags.Static | BindingFlags.NonPublic)!.GetRawConstantValue()!;

        Vector3 rest = Evaluate(Vector3.zero);
        Assert.That(rest.y, Is.EqualTo(gravityMagnitude * 0.025f).Within(0.00001f));
        Assert.That(Evaluate(Vector3.down * gravityMagnitude).magnitude, Is.LessThan(0.00001f));

        Vector3 impact = Evaluate(new Vector3(12f, 1000f, -7f));
        Assert.That(impact.x, Is.EqualTo(12f));
        Assert.That(impact.z, Is.EqualTo(-7f));
        Assert.That(impact.y, Is.EqualTo(1000f + rest.y).Within(0.0002f));
    }

    private static object CreateSettings()
    {
        Type type = DeformationType.GetNestedType("DeformationSettings", BindingFlags.NonPublic)!;
        object settings = Activator.CreateInstance(type)!;
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        type.GetField("FluidHeightScale", flags)!.SetValue(settings, 0.42f);
        type.GetField("SpringStrength", flags)!.SetValue(settings, 250f);
        type.GetField("SpringDamping", flags)!.SetValue(settings, 12f);
        return settings;
    }

    private static float Target(object settings, float load)
        => (float)DeformationType.GetMethod("EvaluateInertialHeightTarget", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, [settings, 0.44f, load])!;

    private static Vector4 Step(object settings, Vector4 state, float load)
        => (Vector4)DeformationType.GetMethod("StepPrimitiveSpring", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, [settings, state, 0.44f, load, 1000f / 120f])!;
}

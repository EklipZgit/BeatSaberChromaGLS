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

    [Test]
    public void FluidImpulseDecompositionSeparatesSteadySupportGravityFromDynamicImpulses()
    {
        Type simulation = DeformationType.Assembly.GetType("ChromaGLS.Settings.FerrofluidGpuSimulation", true)!;
        MethodInfo accelerationMethod = simulation.GetMethod("EvaluatePrimitiveFluidAcceleration", BindingFlags.Static | BindingFlags.NonPublic)!;
        MethodInfo impulseMethod = simulation.GetMethod("EvaluatePrimitiveFluidImpulseAcceleration", BindingFlags.Static | BindingFlags.NonPublic)!;
        Type physics = Assembly.Load("ChromaGLS").GetType("ChromaGLS.Settings.FerrofluidGrabPhysics", true)!;
        float gravityMagnitude = (float)physics.GetField("GravityMagnitude", BindingFlags.Static | BindingFlags.NonPublic)!.GetRawConstantValue()!;

        Vector3 EvaluateAcceleration(Vector3 acceleration) => (Vector3)accelerationMethod.Invoke(null, [acceleration])!;
        (Vector3 impulse, float steadyGravity) EvaluateImpulse(Vector3 acceleration)
        {
            object?[] arguments = [acceleration, 0f];
            Vector3 impulse = (Vector3)impulseMethod.Invoke(null, arguments)!;
            return (impulse, (float)arguments[1]!);
        }

        Vector3[] cases =
        [
            Vector3.zero,
            Vector3.down * gravityMagnitude,
            new Vector3(12f, 1000f, -7f),
            Vector3.down * (2f * gravityMagnitude),
            Vector3.down * (0.5f * gravityMagnitude),
        ];
        (Vector3 impulse, float steadyGravity)[] expected =
        [
            (Vector3.zero, 0.025f * gravityMagnitude),
            (Vector3.zero, 0f),
            (new Vector3(12f, 1000f, -7f), 0.025f * gravityMagnitude),
            (Vector3.down * gravityMagnitude, 0f),
            (Vector3.zero, 0.025f * 0.5f * gravityMagnitude),
        ];

        for (int index = 0; index < cases.Length; index++)
        {
            (Vector3 impulse, float steadyGravity) = EvaluateImpulse(cases[index]);
            Assert.That(impulse.x, Is.EqualTo(expected[index].impulse.x).Within(0.00001f), $"case {index} impulse x");
            Assert.That(impulse.y, Is.EqualTo(expected[index].impulse.y).Within(0.00001f), $"case {index} impulse y");
            Assert.That(impulse.z, Is.EqualTo(expected[index].impulse.z).Within(0.00001f), $"case {index} impulse z");
            Assert.That(steadyGravity, Is.EqualTo(expected[index].steadyGravity).Within(0.00001f), $"case {index} steady gravity");

            Vector3 recombined = impulse + (Vector3.up * steadyGravity);
            Vector3 acceleration = EvaluateAcceleration(cases[index]);
            Assert.That(recombined.x, Is.EqualTo(acceleration.x).Within(0.00001f), $"case {index} recombined x");
            Assert.That(recombined.y, Is.EqualTo(acceleration.y).Within(0.00001f), $"case {index} recombined y");
            Assert.That(recombined.z, Is.EqualTo(acceleration.z).Within(0.00001f), $"case {index} recombined z");
        }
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

using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace ChromaGLS.Tests;

[TestFixture]
internal sealed class FerrofluidSphereBounceTests
{
    private static System.Type PhysicsType => Assembly.Load("ChromaGLS").GetType("ChromaGLS.Settings.FerrofluidGrabPhysics", true)!;

    [Test]
    public void ReboundRetainsConfiguredHeightEfficiency()
    {
        float restitution = (float)PhysicsType.GetField("SphereRestitution", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        float previousEfficiency = 1f - ((1f - (0.468f * 0.468f)) / 3f);
        Assert.That(restitution * restitution, Is.EqualTo(previousEfficiency * 0.9f * 0.9f * 0.9f * 1.05f * 1.05f).Within(0.000001f));
    }

    [Test]
    public void StaticSupportPairScalesEnergyWithoutLoweringSphereBounce()
    {
        MethodInfo method = PhysicsType.GetMethod("EvaluateSphereContactRestitution", BindingFlags.Static | BindingFlags.NonPublic)!;
        Assert.That(method, Is.Not.Null);
        float light = (float)method.Invoke(null, new object[] { 0.85f })!;
        Assert.That(light * light, Is.EqualTo(0.85f * 0.85f * 0.9f * 0.9f * 1.05f * 1.05f).Within(0.000001f));
        float sphere = (float)PhysicsType.GetField("SphereRestitution", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        Assert.That((float)method.Invoke(null, new object[] { sphere })!, Is.EqualTo(sphere).Within(0.000001f));
        Assert.That(light, Is.GreaterThan(sphere));
    }

    [Test]
    public void RestingContactCannotRelaunchAtLongerFixedStep()
    {
        MethodInfo method = PhysicsType.GetMethod("EvaluateSphereFloorReboundVelocity", BindingFlags.Static | BindingFlags.NonPublic)!;
        Assert.That(method, Is.Not.Null);
        Assert.That((float)method.Invoke(null, new object[] { -0.00001f, 0f, 1f / 30f, 2f })!, Is.EqualTo(0f));
    }

    [TestCase(0.02f)]
    [TestCase(0.011111111f)]
    public void LowFloorReboundIncludesPendingGravityAndPreservesStrongerSolverBounce(float dt)
    {
        MethodInfo method = PhysicsType.GetMethod("EvaluateSphereFloorReboundVelocity", BindingFlags.Static | BindingFlags.NonPublic)!;
        Assert.That(method, Is.Not.Null, "Visible sphere rebounds must survive the engine's global cutoff.");
        float restitution = (float)PhysicsType.GetField("SphereRestitution", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        float expected = (0.9f + (12.397f * dt)) * restitution;
        Assert.That((float)method.Invoke(null, new object[] { -0.9f, 0f, dt, 2f })!, Is.EqualTo(expected).Within(0.000001f));
        Assert.That((float)method.Invoke(null, new object[] { -0.9f, 2f, dt, 2f })!, Is.EqualTo(2f));
    }

    [TestCase(0f, 0f)]
    [TestCase(0.3f, 0.2f)]
    [TestCase(-0.1f, 0f)]
    [TestCase(-3f, 2.3f)]
    public void FloorReboundLeavesRestOutboundAndAboveThresholdContactsNative(float incoming, float resolved)
    {
        MethodInfo method = PhysicsType.GetMethod("EvaluateSphereFloorReboundVelocity", BindingFlags.Static | BindingFlags.NonPublic)!;
        Assert.That(method, Is.Not.Null);
        Assert.That((float)method.Invoke(null, new object[] { incoming, resolved, 0.02f, 2f })!, Is.EqualTo(resolved));
    }

    [Test]
    public void SubMillimetreImpactStillReboundsAtFineStep()
    {
        MethodInfo method = PhysicsType.GetMethod("EvaluateSphereFloorReboundVelocity", BindingFlags.Static | BindingFlags.NonPublic)!;
        float restitution = (float)PhysicsType.GetField("SphereRestitution", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        float dt = 1f / 250f;
        float expected = (0.1f + (12.397f * dt)) * restitution;
        Assert.That((float)method.Invoke(null, new object[] { -0.1f, 0f, dt, 2f })!, Is.EqualTo(expected).Within(0.000001f));
    }
}

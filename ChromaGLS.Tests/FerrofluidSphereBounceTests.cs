using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace ChromaGLS.Tests;

[TestFixture]
internal sealed class FerrofluidSphereBounceTests
{
    private static System.Type PhysicsType => Assembly.Load("ChromaGLS").GetType("ChromaGLS.Settings.FerrofluidGrabPhysics", true)!;

    private static MethodInfo PhysicsMethod(string name, params System.Type[] parameterTypes)
        => PhysicsType.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic, null, parameterTypes, null)
            ?? throw new AssertionException($"Missing physics method: {name}");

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
        MethodInfo method = PhysicsMethod("EvaluateSphereContactRestitution", typeof(float));
        Assert.That(method, Is.Not.Null);
        float light = (float)method.Invoke(null, new object[] { 0.85f })!;
        Assert.That(light * light, Is.EqualTo(0.85f * 0.85f * 0.9f * 0.9f * 1.05f * 1.05f).Within(0.000001f));
        float sphere = (float)PhysicsType.GetField("SphereRestitution", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        Assert.That((float)method.Invoke(null, new object[] { sphere })!, Is.EqualTo(sphere).Within(0.000001f));
        Assert.That(light, Is.GreaterThan(sphere));
    }

    [Test]
    public void RestingContactCannotRelaunch()
    {
        MethodInfo method = PhysicsMethod("EvaluateSphereFloorReboundVelocity", typeof(float), typeof(float), typeof(float), typeof(float));
        Assert.That(method, Is.Not.Null);
        Assert.That((float)method.Invoke(null, new object[] { -0.00001f, 0f, 0f, 2f })!, Is.EqualTo(0f));
    }

    [TestCase(0.002f)]
    [TestCase(0.01f)]
    public void LowFloorReboundIncludesRemainingFallAndPreservesStrongerSolverBounce(float gap)
    {
        MethodInfo method = PhysicsMethod("EvaluateSphereFloorReboundVelocity", typeof(float), typeof(float), typeof(float), typeof(float));
        Assert.That(method, Is.Not.Null, "Visible sphere rebounds must survive the engine's global cutoff.");
        float restitution = (float)PhysicsType.GetField("SphereRestitution", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        float expected = Mathf.Sqrt((0.9f * 0.9f) + (2f * 12.397f * gap)) * restitution;
        Assert.That((float)method.Invoke(null, new object[] { -0.9f, 0f, gap, 2f })!, Is.EqualTo(expected).Within(0.000001f));
        Assert.That((float)method.Invoke(null, new object[] { -0.9f, 2f, gap, 2f })!, Is.EqualTo(2f));
    }

    [TestCase(0f, 0f)]
    [TestCase(0.3f, 0.2f)]
    [TestCase(-0.1f, 0f)]
    [TestCase(-3f, 2.3f)]
    public void FloorReboundLeavesRestOutboundAndAboveThresholdContactsNative(float incoming, float resolved)
    {
        MethodInfo method = PhysicsMethod("EvaluateSphereFloorReboundVelocity", typeof(float), typeof(float), typeof(float), typeof(float));
        Assert.That(method, Is.Not.Null);
        Assert.That((float)method.Invoke(null, new object[] { incoming, resolved, 0f, 2f })!, Is.EqualTo(resolved));
    }

    [TestCase(0.00099f, false)]
    [TestCase(0.001f, true)]
    [TestCase(0.00101f, true)]
    public void ReboundContinuesDownToOneMillimetre(float reboundHeight, bool bounces)
    {
        MethodInfo method = PhysicsMethod("EvaluateSphereFloorReboundVelocity", typeof(float), typeof(float), typeof(float), typeof(float));
        float restitution = (float)PhysicsType.GetField("SphereRestitution", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        float impactSpeed = Mathf.Sqrt(2f * 12.397f * reboundHeight) / restitution;
        float result = (float)method.Invoke(null, new object[] { -impactSpeed, 0f, 0f, 2f })!;
        Assert.That(result, Is.EqualTo(bounces ? impactSpeed * restitution : 0f).Within(0.000001f));
    }
}

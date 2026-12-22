using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace ChromaGLS.Tests;

[TestFixture]
internal sealed class FerrofluidCubeCornerResistanceTests
{
    private static MethodInfo GetPhysicsMethod(string name)
        => Assembly.Load("ChromaGLS").GetType("ChromaGLS.Settings.FerrofluidGrabPhysics", true)!
            .GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new AssertionException($"Missing physics method: {name}");

    private static float OldSpinBrake(float angularSpeed, float deltaTime)
        => (float)GetPhysicsMethod("EvaluateFloorSpinAngularAcceleration").Invoke(null, [angularSpeed, deltaTime])!;

    private static float CornerSpinBrake(float angularSpeed, float deltaTime, bool cornerTop)
        => (float)GetPhysicsMethod("EvaluateCubeFloorSpinAngularAcceleration").Invoke(null, [angularSpeed, deltaTime, cornerTop])!;

    [Test]
    public void CornerTopSpinBrakeIsFiftyPercentStronger()
    {
        Assert.That(CornerSpinBrake(100f, 0.02f, true), Is.EqualTo(1.5f * OldSpinBrake(100f, 0.02f)).Within(0.0001f));
        Assert.That(CornerSpinBrake(-100f, 0.02f, true), Is.EqualTo(1.5f * OldSpinBrake(-100f, 0.02f)).Within(0.0001f));
        Assert.That(CornerSpinBrake(100f, 0.02f, false), Is.EqualTo(OldSpinBrake(100f, 0.02f)).Within(0.0001f));
        Assert.That(CornerSpinBrake(-100f, 0.02f, false), Is.EqualTo(OldSpinBrake(-100f, 0.02f)).Within(0.0001f));
    }

    [Test]
    public void CornerTopSpinBrakeDoesNotOvershootAtRest()
    {
        foreach (float omega in new[] { 0.001f, -0.001f })
        {
            float step = omega + (CornerSpinBrake(omega, 0.02f, true) * 0.02f);
            Assert.That(Mathf.Abs(step), Is.LessThanOrEqualTo(0.000001f), "the last braked step must land at rest instead of reversing");
        }
    }
}

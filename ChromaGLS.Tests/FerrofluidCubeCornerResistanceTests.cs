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

    private static float TravelFriction(float bodyFriction, float floorFriction)
        => (float)GetPhysicsMethod("EvaluateCubeCornerTravelMaterialFriction").Invoke(null, [bodyFriction, floorFriction])!;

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

    [Test]
    public void MovingCornerCoefficientRaisesCombinedGripFiftyPercent()
    {
        const float body = 0.6f;
        foreach (float floor in new[] { 0f, 0.15f, 0.34f, 0.8f, 1f })
        {
            float coefficient = TravelFriction(body, floor);
            Assert.That(!float.IsNaN(coefficient) && !float.IsInfinity(coefficient) && coefficient >= 0f, Is.True, $"coefficient must stay finite and nonnegative at floor {floor}");
            Assert.That(coefficient * floor, Is.EqualTo(1.5f * Mathf.Min(body, floor)).Within(0.0001f), $"combined grip at floor {floor}");
        }
    }
}

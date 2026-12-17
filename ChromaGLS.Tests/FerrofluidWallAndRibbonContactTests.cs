using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace ChromaGLS.Tests;

[TestFixture]
internal sealed class FerrofluidWallAndRibbonContactTests
{
    private static readonly Type PhysicsType = GetPluginType("ChromaGLS.Settings.FerrofluidGrabPhysics");
    private static readonly Type EnclosureType = GetPluginType("ChromaGLS.Settings.FerrofluidGrabEnclosure");

    [Test]
    public void TranslationalSubstepsBoundTravelToFourCentimeters()
    {
        MethodInfo method = GetPhysicsMethod("EvaluateTranslationalPhysicsSubsteps");

        Assert.That(TranslationalSubsteps(method, 0f, 0.02f), Is.EqualTo(1));
        Assert.That(TranslationalSubsteps(method, 2f, 0f), Is.EqualTo(1));
        Assert.That(TranslationalSubsteps(method, 2f, 0.02f), Is.EqualTo(1), "exactly 4 cm remains one step");
        Assert.That(TranslationalSubsteps(method, 2.1f, 0.02f), Is.EqualTo(2));
        Assert.That(TranslationalSubsteps(method, 10f, 0.02f), Is.EqualTo(5));
        Assert.That(TranslationalSubsteps(method, 100f, 0.02f), Is.EqualTo(16), "the substep count is capped");
    }

    [Test]
    public void SphereEnclosureWallContactUsesCylinderRadialNormal()
    {
        object enclosure = CreateEnclosure(3f, new Vector3(0f, 0f, -3f), 2f);
        EvaluateSphereWall(enclosure, new Vector3(2.8f, 0.4f, 0.5f), 0.5f, out Vector3 point, out Vector3 normal, out float separation);

        AssertVector(normal, new Vector3(-0.9844276f, 0f, -0.1757906f), 0.0001f, "the cylinder normal points horizontally inward");
        Assert.That(separation, Is.EqualTo(-0.3442925f).Within(0.0001f));
        Assert.That(point.y, Is.EqualTo(0.4f).Within(0.0001f), "the contact stays at sphere-center height");
    }

    [Test]
    public void SphereEnclosureWallContactUsesStraightSideNormalBehindCenter()
    {
        object enclosure = CreateEnclosure(3f, new Vector3(0f, 0f, -3f), 2f);
        EvaluateSphereWall(enclosure, new Vector3(2.9f, 0f, -1f), 0.5f, out Vector3 point, out Vector3 normal, out float separation);

        AssertVector(normal, Vector3.left, 0.0001f);
        Assert.That(separation, Is.EqualTo(-0.4f).Within(0.0001f));
        AssertVector(point, new Vector3(3f, 0f, -1f), 0.0001f);
    }

    [Test]
    public void SphereEnclosureWallContactUsesRearCapWhenCloser()
    {
        object enclosure = CreateEnclosure(3f, new Vector3(0f, 0f, -3f), 2f);
        EvaluateSphereWall(enclosure, new Vector3(0f, 0f, -3.2f), 0.5f, out Vector3 point, out Vector3 normal, out float separation);

        AssertVector(normal, Vector3.forward, 0.0001f);
        Assert.That(separation, Is.EqualTo(-0.7f).Within(0.0001f));
        AssertVector(point, new Vector3(0f, 0f, -3f), 0.0001f);
    }

    [Test]
    public void SphereEnclosureWallContactUsesCroppedRearPlaneInsideCylinder()
    {
        object enclosure = CreateEnclosure(3f, new Vector3(0f, 0f, -1f), 0f);
        EvaluateSphereWall(enclosure, new Vector3(1.5f, 0f, -1.1f), 0.5f, out Vector3 point, out Vector3 normal, out float separation);

        AssertVector(normal, Vector3.forward, 0.0001f);
        Assert.That(separation, Is.EqualTo(-0.6f).Within(0.0001f));
        AssertVector(point, new Vector3(1.5f, 0f, -1f), 0.0001f);
    }

    [Test]
    public void CubeWallAlignedFaceNormalSnapsToExactCylinderNormal()
    {
        object enclosure = CreateEnclosure(3f, new Vector3(0f, 0f, -3f), 0f);
        Vector3 approximate = Quaternion.Euler(0f, 5f, 8f) * Vector3.left;
        bool aligned = ResolveCubeWall(enclosure, new Vector3(3f, 0.2f, 0f), approximate, out Vector3 resolved);

        Assert.That(aligned, Is.True);
        AssertVector(resolved, Vector3.left, 0.000001f, "the snapped normal is exactly horizontal");
    }

    [Test]
    public void CubeWallRejectsEdgeSatNormalSixtyDegreesOff()
    {
        object enclosure = CreateEnclosure(3f, new Vector3(0f, 0f, -3f), 0f);
        Vector3 edgeNormal = Quaternion.AngleAxis(60f, Vector3.up) * Vector3.left;
        bool aligned = ResolveCubeWall(enclosure, new Vector3(3f, 0f, 0f), edgeNormal, out Vector3 resolved);

        Assert.That(aligned, Is.False);
        AssertVector(resolved, Vector3.left, 0.000001f);
    }

    [Test]
    public void CubeWallAcceptsCroppedRearPlaneNormal()
    {
        object enclosure = CreateEnclosure(3f, new Vector3(0f, 0f, -1f), 0f);
        bool aligned = ResolveCubeWall(enclosure, new Vector3(2f, 0f, -1f), Vector3.forward, out Vector3 resolved);

        Assert.That(aligned, Is.True);
        AssertVector(resolved, Vector3.forward, 0.000001f);
    }

    [Test]
    public void RibbonRejectsPositiveSeparationTangentSeamNormal()
    {
        Vector3 tangent = new Vector3(1f, 0f, 0.5f).normalized;
        bool valid = CleanRibbon(tangent, 0.01f, new Vector3(0.5f, 0f, 0.125f), out Vector3 cleaned);

        Assert.That(valid, Is.False);
        AssertVector(cleaned, tangent, 0.000001f);
    }

    [Test]
    public void RibbonProjectsMildlyTiltedNormalOrthogonalToTangent()
    {
        Vector3 tangent = new Vector3(1f, 0f, 0.5f).normalized;
        Vector3 tilted = (Vector3.up + (tangent * 0.1f)).normalized;
        Vector3 point = new(0.5f, 0f, 0.125f);
        bool valid = CleanRibbon(tilted, 0f, point, out Vector3 cleaned);

        Assert.That(valid, Is.True);
        Assert.That(cleaned, Is.Not.EqualTo(tilted));
        Assert.That(Vector3.Dot(cleaned, tangent), Is.EqualTo(0f).Within(0.000001f));
        Assert.That(cleaned.y, Is.GreaterThan(0.99f));
    }

    [Test]
    public void RibbonPreservesValidTopNormal()
    {
        Vector3 point = new(0.5f, 0.02f, 0.125f);
        bool valid = CleanRibbon(Vector3.up, 0f, point, out Vector3 cleaned);

        Assert.That(valid, Is.True);
        AssertVector(cleaned, Vector3.up, 0.000001f);
    }

    [Test]
    public void RibbonPreservesEndCapNormalEvenWhenTangentAligned()
    {
        Vector3 tangent = new Vector3(1f, 0f, 1f).normalized;
        Vector3 point = new(1f, 0f, 0.5f);
        bool valid = CleanRibbon(tangent, 0.01f, point, out Vector3 cleaned);

        Assert.That(valid, Is.True);
        AssertVector(cleaned, tangent, 0.000001f);
    }

    [Test]
    public void SphereSpeculativeContactPruningUsesSeparationWindowAndClosingBudget()
    {
        MethodInfo method = GetPhysicsMethod("ShouldIgnoreSphereSpeculativeContact");

        Assert.That(IgnoreSphere(method, 0.0005f, 0f, 10f, 0.02f, 0.001f), Is.False, "the closest contact remains");
        Assert.That(IgnoreSphere(method, 0.0011f, 0f, 10f, 0.02f, 0.2f), Is.True, "secondary contacts beyond 1 mm are pruned");
        Assert.That(IgnoreSphere(method, 0.0005f, 0f, 0f, 0.02f, 0.001f), Is.False, "inside the closing budget remains");
        Assert.That(IgnoreSphere(method, 0.005f, 0.0045f, 0f, 0.02f, 0.001f), Is.True, "outside the closing budget is speculative");
        Assert.That(IgnoreSphere(method, -0.01f, -0.01f, 0f, 0.02f, 0.001f), Is.False, "penetrating contacts are never speculative");
    }

    [Test]
    public void HorizontalTangentialSpeedIgnoresVerticalAndNormalMotion()
    {
        MethodInfo method = GetPhysicsMethod("EvaluateHorizontalTangentialSpeed");
        Vector3 velocity = new(3f, 8f, 4f);
        float tangent = (float)method.Invoke(null, [velocity, Vector3.left])!;
        Assert.That(tangent, Is.EqualTo(4f).Within(0.000001f));

        Vector3 diagonalNormal = new Vector3(0.6f, 0.5f, 0.8f).normalized;
        Vector3 horizontalNormal = new Vector3(0.6f, 0f, 0.8f).normalized;
        Vector3 horizontalVelocity = new(3f, 0f, 4f);
        float expected = (horizontalVelocity - (horizontalNormal * Vector3.Dot(horizontalVelocity, horizontalNormal))).magnitude;
        Assert.That((float)method.Invoke(null, [velocity, diagonalNormal])!, Is.EqualTo(expected).Within(0.000001f));
    }

    [TestCase(10f, 3f, false)]
    [TestCase(10f, 1.5f, true)]
    [TestCase(6f, 2f, true)]
    [TestCase(4f, 2.6f, false)]
    public void WallLockFollowsReflectionAngleAcrossImpactSpeeds(float speed, float angleDegrees, bool expectedLock)
    {
        float radians = angleDegrees * Mathf.Deg2Rad;
        bool locked = ShouldLockWallContact(
            speed * Mathf.Sin(radians),
            speed * Mathf.Cos(radians),
            0.8f,
            2f,
            0.04f);
        Assert.That(locked, Is.EqualTo(expectedLock));
    }

    [Test]
    public void WallLockAngleZeroDisablesSmoothAngleLocking()
    {
        bool locked = ShouldLockWallContact(0.2f, 10f, 0.8f, 0f, 0f);
        Assert.That(locked, Is.False);
    }

    [Test]
    public void WallLockAngleCanBeRaisedToLockSteeperImpacts()
    {
        float radians = 10f * Mathf.Deg2Rad;
        float incoming = 10f * Mathf.Sin(radians);
        float tangent = 10f * Mathf.Cos(radians);
        Assert.That(ShouldLockWallContact(incoming, tangent, 0.8f, 2f, 0.04f), Is.False);
        Assert.That(ShouldLockWallContact(incoming, tangent, 0.8f, 12f, 0.04f), Is.True);
    }

    [Test]
    public void MinimumWallReboundSpeedLocksStraightOnSlowImpacts()
    {
        Assert.That(ShouldLockWallContact(0.02f, 0f, 0.8f, 2f, 0.04f), Is.True);
        Assert.That(ShouldLockWallContact(0.1f, 0f, 0.8f, 2f, 0.04f), Is.False);
        Assert.That(ShouldLockWallContact(0.02f, 0f, 0.8f, 2f, 0f), Is.False, "a zero minimum keeps straight-on impacts native");
    }

    [Test]
    public void WallBounceRestitutionIsZeroOnlyWhenLocked()
    {
        MethodInfo method = GetPhysicsMethod("EvaluateWallBounceRestitution");
        Assert.That((float)method.Invoke(null, [1f, 5f, 0.8f, 2f, 0.04f])!, Is.EqualTo(0.8f).Within(0.000001f));
        Assert.That((float)method.Invoke(null, [0.2f, 10f, 0.8f, 2f, 0.04f])!, Is.EqualTo(0f));
        Assert.That((float)method.Invoke(null, [1f, 5f, 0f, 2f, 0.04f])!, Is.EqualTo(0f));
    }

    private static bool ShouldLockWallContact(
        float incomingNormalSpeed,
        float horizontalTangentialSpeed,
        float wallRestitution,
        float lockAngleDegrees,
        float minimumReboundSpeed)
        => (bool)GetPhysicsMethod("ShouldLockWallContact").Invoke(
            null,
            [incomingNormalSpeed, horizontalTangentialSpeed, wallRestitution, lockAngleDegrees, minimumReboundSpeed])!;

    private static int TranslationalSubsteps(MethodInfo method, float linearSpeed, float deltaTime)
        => (int)method.Invoke(null, [linearSpeed, deltaTime])!;

    private static bool IgnoreSphere(
        MethodInfo method,
        float separation,
        float minimumSeparation,
        float closing,
        float deltaTime,
        float contactOffset)
        => (bool)method.Invoke(null, [separation, minimumSeparation, closing, deltaTime, contactOffset])!;

    private static object CreateEnclosure(float radius, Vector3 rearPoint, float rearExtension)
    {
        ConstructorInfo constructor = EnclosureType.GetConstructor(
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null,
            [typeof(Vector3), typeof(float), typeof(Vector3), typeof(Vector3), typeof(float), typeof(float)],
            null)
            ?? throw new AssertionException("Missing six-argument enclosure constructor");
        return constructor.Invoke([Vector3.zero, radius, rearPoint, Vector3.forward, 0f, rearExtension]);
    }

    private static void EvaluateSphereWall(
        object enclosure,
        Vector3 center,
        float radius,
        out Vector3 point,
        out Vector3 normal,
        out float separation)
    {
        object[] arguments = [enclosure, center, radius, default(Vector3), default(Vector3), 0f];
        GetPhysicsMethod("EvaluateSphereEnclosureWallContact").Invoke(null, arguments);
        point = (Vector3)arguments[3]!;
        normal = (Vector3)arguments[4]!;
        separation = (float)arguments[5]!;
    }

    private static bool ResolveCubeWall(object enclosure, Vector3 point, Vector3 normal, out Vector3 resolved)
    {
        object[] arguments = [enclosure, point, normal, default(Vector3)];
        bool result = (bool)GetPhysicsMethod("TryResolveCubeWallContactNormal").Invoke(null, arguments)!;
        resolved = (Vector3)arguments[3]!;
        return result;
    }

    private static bool CleanRibbon(Vector3 normal, float separation, Vector3 point, out Vector3 cleaned)
    {
        object[] arguments =
        [
            Vector3.zero,
            Quaternion.identity,
            Quaternion.identity,
            0.5f,
            1f,
            1f,
            point,
            normal,
            separation,
            default(Vector3),
        ];
        bool result = (bool)GetPhysicsMethod("TryCleanRibbonContactNormal").Invoke(null, arguments)!;
        cleaned = (Vector3)arguments[9]!;
        return result;
    }

    private static void AssertVector(Vector3 actual, Vector3 expected, float tolerance, string? message = null)
    {
        Assert.That(actual.x, Is.EqualTo(expected.x).Within(tolerance), message);
        Assert.That(actual.y, Is.EqualTo(expected.y).Within(tolerance), message);
        Assert.That(actual.z, Is.EqualTo(expected.z).Within(tolerance), message);
    }

    private static MethodInfo GetPhysicsMethod(string name)
        => PhysicsType.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new AssertionException($"Missing physics method: {name}");

    private static Type GetPluginType(string typeName)
        => Assembly.Load("ChromaGLS").GetType(typeName, throwOnError: false)
            ?? throw new AssertionException($"Missing plugin type: {typeName}");
}

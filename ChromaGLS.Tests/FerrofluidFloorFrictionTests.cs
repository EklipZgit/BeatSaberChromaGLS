using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace ChromaGLS.Tests;

[TestFixture]
internal sealed class FerrofluidFloorFrictionTests
{
    [Test]
    public void CubeImpactSpinGateOnlyAppliesToFastSpin()
    {
        MethodInfo gate = GetPhysicsMethod("IsCubeImpactSpinActive");
        Assert.That(gate, Is.Not.Null, "External bumps need a fast-spin gate.");
        string configuration = Assembly.Load("ChromaGLS")
            .GetCustomAttribute<AssemblyConfigurationAttribute>()!
            .Configuration;
        bool modern = new Version(configuration.Split('-')[1]) >= new Version(1, 40, 8);
        Vector3 diagonal = new Vector3(1f, 1f, 1f).normalized * 10f;
        Assert.That((bool)gate!.Invoke(null, [diagonal])!, Is.True, "Fast diagonal spin activates the impact bias.");
        Assert.That((bool)gate.Invoke(null, [-diagonal])!, Is.True, "Sign does not matter for the spin gate.");
        Assert.That((bool)gate.Invoke(null, [new Vector3(10f, 0f, 0f)])!, Is.EqualTo(modern), "Only the modern gate applies to axis-aligned spin.");
        Assert.That((bool)gate.Invoke(null, [diagonal.normalized * 0.5f])!, Is.False, "Slow diagonal spin stays native.");
        Assert.That((bool)gate.Invoke(null, [Vector3.zero])!, Is.False, "No spin stays native.");
    }

    [Test]
    public void CubeFaceSettlingDampsTippingButPreservesFaceNormalTwist()
    {
        MethodInfo settling = GetPhysicsMethod("EvaluateCubeFaceSettlingAngularVelocity");
        Assert.That(settling, Is.Not.Null, "Settling must damp tipping without braking twist about the landing face.");

        Quaternion rotation = Quaternion.Euler(0f, 25f, 2f);
        Vector3 normal = rotation * Vector3.up;
        Vector3 tipping = rotation * Vector3.right * 2f;
        Vector3 omega = (normal * 50f) + tipping;
        Vector3 result = (Vector3)settling!.Invoke(null, [rotation, omega, 10f, 0.02f])!;
        Assert.That(Vector3.Dot(result, normal), Is.EqualTo(50f).Within(0.0001f), "Twist about the landing face is preserved.");
        Vector3 dampedTip = result - (normal * Vector3.Dot(result, normal));
        Assert.That(dampedTip.magnitude, Is.EqualTo(2f * Mathf.Exp(-0.2f)).Within(0.0001f), "The tipping component decays at the settling rate.");
        Assert.That(Vector3.Dot(dampedTip.normalized, tipping.normalized), Is.EqualTo(1f).Within(0.0001f), "The tipping direction is unchanged.");

        Vector3 reversed = (Vector3)settling.Invoke(null, [rotation, -omega, 10f, 0.02f])!;
        Assert.That(Vector3.Dot(reversed, normal), Is.EqualTo(-50f).Within(0.0001f), "Negative twist is preserved.");

        Vector3 pureTwist = (Vector3)settling.Invoke(null, [rotation, normal * 60f, 100000f, 0.02f])!;
        Assert.That(pureTwist.magnitude, Is.EqualTo(60f).Within(0.001f), "Pure face-normal spin is untouched even at an extreme rate.");

        Quaternion tipped = Quaternion.Euler(0f, 0f, 5f);
        Vector3 pureTip = Vector3.forward * 2f;
        Vector3 oldWay = pureTip * Mathf.Exp(-10f * 0.02f);
        Vector3 newWay = (Vector3)settling.Invoke(null, [tipped, pureTip, 10f, 0.02f])!;
        Assert.That(newWay.x, Is.EqualTo(oldWay.x).Within(0.0001f));
        Assert.That(newWay.y, Is.EqualTo(oldWay.y).Within(0.0001f));
        Assert.That(newWay.z, Is.EqualTo(oldWay.z).Within(0.0001f), "Pure tipping still decays exactly like the old whole-vector exponential.");
    }

    [Test]
    public void CubeSpeculativeContactIgnoresAngularGhostReachOnly()
    {
        MethodInfo shouldIgnore = GetPhysicsMethod("ShouldIgnoreCubeSpeculativeContact");
        Assert.That(shouldIgnore, Is.Not.Null, "Spinning cubes must reject contacts beyond the linear closing budget.");

        Assert.That((bool)shouldIgnore!.Invoke(null, [0.15f, 0f, 0.02f, 0.02f])!, Is.True, "Far contact with no closing speed is an angular ghost.");
        Assert.That((bool)shouldIgnore.Invoke(null, [0.15f, 1f, 0.02f, 0.02f])!, Is.True, "1 m/s cannot close 0.15 m within one step.");
        Assert.That((bool)shouldIgnore.Invoke(null, [-0.01f, 0f, 0.02f, 0.02f])!, Is.False, "A penetrating contact is never an angular ghost.");
        Assert.That((bool)shouldIgnore.Invoke(null, [0.15f, 25f, 0.02f, 0.02f])!, Is.False, "A 25 m/s approach legitimately closes 0.15 m within one step.");
        Assert.That((bool)shouldIgnore.Invoke(null, [0.15f, -10f, 0.02f, 0.02f])!, Is.True, "Receding bodies do not grow the reach budget.");
        Assert.That((bool)shouldIgnore.Invoke(null, [0.04f, 1f, 0.02f, 0.02f])!, Is.False, "A contact exactly at the closing budget stays accepted.");
    }

    [Test]
    public void CubeImpactMaxImpulseBoundsSpinKickButKeepsTranslationalBounce()
    {
        MethodInfo impulse = GetPhysicsMethod("EvaluateCubeImpactMaxImpulse");
        Assert.That(impulse, Is.Not.Null, "Spin resistance needs a per-contact impulse cap that preserves real impacts.");

        Assert.That((float)impulse!.Invoke(null, [1f, 0f, 0.468f, 1])!, Is.EqualTo(2f), "No closing speed leaves only the fixed kick budget.");
        Assert.That((float)impulse.Invoke(null, [1f, 1f, 0.468f, 1])!, Is.EqualTo(3.468f), "Translational closing speed adds its (1+e) budget.");
        Assert.That((float)impulse.Invoke(null, [1f, 25f, 0.468f, 1])!, Is.GreaterThanOrEqualTo(36.7f), "A real fast impact keeps a large impulse budget.");
        float single = (float)impulse.Invoke(null, [1f, 1f, 0.468f, 1])!;
        float quad = (float)impulse.Invoke(null, [1f, 1f, 0.468f, 4])!;
        Assert.That(quad * 4f, Is.EqualTo(single).Within(0.0001f), "Splitting a pair across four contacts keeps the same total budget.");
        Assert.That((float)impulse.Invoke(null, [2f, 0f, 0.468f, 1])!, Is.EqualTo(4f), "The kick budget scales with body mass.");
    }

    [Test]
    public void ConfiguredImpactInertiaScaleRespectsResistance()
    {
        MethodInfo scale = GetPhysicsMethod("EvaluateConfiguredCubeImpactInverseInertiaScale");
        Assert.That(scale, Is.Not.Null, "Spin resistance needs a configured per-pair inertia scale.");

        Vector3 fastSpin = new Vector3(1f, 1f, 1f).normalized * 10f;
        Assert.That((float)scale!.Invoke(null, [fastSpin, 1f])!, Is.EqualTo(1f).Within(0.0001f), "resistance 1 is native behavior");
        Assert.That((float)scale.Invoke(null, [fastSpin, 2f])!, Is.EqualTo(0.5f).Within(0.0001f));
        Assert.That((float)scale.Invoke(null, [fastSpin, 8f])!, Is.EqualTo(0.125f).Within(0.0001f), "configured resistance scales the inverse inertia");
        Assert.That((float)scale.Invoke(null, [fastSpin, 16f])!, Is.EqualTo(0.0625f).Within(0.0001f));
        Assert.That((float)scale.Invoke(null, [fastSpin, 0f])!, Is.EqualTo(1f).Within(0.0001f), "resistance clamps at the native floor");
        Assert.That((float)scale.Invoke(null, [fastSpin, 32f])!, Is.EqualTo(0.0625f).Within(0.0001f), "resistance clamps at the configured cap");
        Assert.That((float)scale.Invoke(null, [new Vector3(0f, 0.5f, 0f), 16f])!, Is.EqualTo(1f).Within(0.0001f), "slow spin always keeps the native tensor");
    }

    [Test]
    public void ConfiguredImpactKickBoundsExtraSpinImpulse()
    {
        MethodInfo impulse = GetPhysicsMethod("EvaluateConfiguredCubeImpactMaxImpulse");
        Assert.That(impulse, Is.Not.Null, "The spin kick limit needs a configured per-contact impulse cap.");

        Assert.That((float)impulse!.Invoke(null, [1f, 1f, 0.468f, 1, 0f])!, Is.EqualTo(1.468f).Within(0.0001f), "kick 0 removes the extra spin impulse but keeps translational bounce");
        Assert.That((float)impulse.Invoke(null, [1f, 0f, 0.468f, 1, 6f])!, Is.EqualTo(6f), "a configured kick of six keeps that budget without closing speed");
        Assert.That(
            (float)impulse.Invoke(null, [1f, 1f, 0.468f, 1, 10f])!,
            Is.GreaterThan((float)impulse.Invoke(null, [1f, 1f, 0.468f, 1, 4f])!),
            "a higher kick limit monotonically raises the extra impulse");
        Assert.That((float)impulse.Invoke(null, [1f, 1f, 0.468f, 1, 20f])!, Is.EqualTo((float)impulse.Invoke(null, [1f, 1f, 0.468f, 1, 10f])!), "the kick limit clamps at 10");
        MethodInfo wrapper = GetPhysicsMethod("EvaluateCubeImpactMaxImpulse");
        Assert.That(
            (float)wrapper!.Invoke(null, [1f, 1f, 0.468f, 1])!,
            Is.EqualTo((float)impulse.Invoke(null, [1f, 1f, 0.468f, 1, 2f])!).Within(0.0001f),
            "the wrapper uses the current default kick budget");
    }

    [Test]
    public void DefaultCubeFloorPairsUseModerateFaceGrip()
    {
        float floor = GetPhysicsFloat("DefaultFloorFriction");
        Assert.That(MaterialFriction(GetPhysicsFloat("DefaultCubeFloorFriction")) * floor, Is.EqualTo(.476f).Within(0.001f), "the default dynamic pair must retain cube floor grip");
        Assert.That(MaterialFriction(GetPhysicsFloat("DefaultCubeFloorStaticFriction")) * floor, Is.EqualTo(.476f).Within(0.001f), "the default static pair must retain cube floor grip");
    }

    [Test]
    public void CubeShellInertiaMatchesUniformDensityShellAtEqualMass()
    {
        MethodInfo shell = GetPhysicsMethod("EvaluateCubeShellInertia");
        float solidMoment = .55f * .55f / 6f;
        float actual = (float)shell.Invoke(null, [Vector3.one * solidMoment])!;
        Assert.That(actual, Is.EqualTo(0.07618582f).Within(0.00001f));
    }

    [Test]
    public void FloorSpinAngularDecelerationBrakesSignedSpinTowardZero()
    {
        MethodInfo accel = GetPhysicsMethod("EvaluateFloorSpinAngularAcceleration");
        Assert.That(accel, Is.Not.Null, "Corner spin needs a floor-only torsional deceleration helper.");
        float decel = GetPhysicsFloat("FloorSpinAngularDeceleration");
        Assert.That(decel, Is.EqualTo(20f * 2f * Mathf.PI / 90f).Within(0.001f), "20 RPS must bleed to rest in 90 seconds.");

        float positive = (float)accel!.Invoke(null, [50f, 0.02f])!;
        Assert.That(positive, Is.EqualTo(-decel).Within(0.0001f), "Positive spin decelerates at the 90-second rate.");
        float negative = (float)accel.Invoke(null, [-50f, 0.02f])!;
        Assert.That(negative, Is.EqualTo(decel).Within(0.0001f), "Negative spin mirrors the brake.");
        Assert.That((float)accel.Invoke(null, [0f, 0.02f])!, Is.EqualTo(0f), "No spin means no torque.");
    }

    [Test]
    public void FloorSpinAngularDecelerationNeverOvershootsRest()
    {
        MethodInfo accel = GetPhysicsMethod("EvaluateFloorSpinAngularAcceleration");
        Assert.That(accel, Is.Not.Null);
        float decel = GetPhysicsFloat("FloorSpinAngularDeceleration");

        float tiny = (float)accel!.Invoke(null, [0.005f, 0.02f])!;
        Assert.That(tiny, Is.EqualTo(-0.25f).Within(0.0001f), "The last step stops exactly at rest instead of reversing sign.");
        Assert.That((float)accel.Invoke(null, [-0.005f, 0.02f])!, Is.EqualTo(0.25f).Within(0.0001f));

        float slowA = (float)accel.Invoke(null, [1f, 0.01f])!;
        float slowB = (float)accel.Invoke(null, [1f, 0.05f])!;
        Assert.That(slowA, Is.EqualTo(-decel).Within(0.0001f));
        Assert.That(slowB, Is.EqualTo(-decel).Within(0.0001f), "The rate is a deceleration, not a per-step loss.");
    }

    [Test]
    public void FloorSpinDecelerationIntegratesToRestInNinetySeconds()
    {
        MethodInfo accel = GetPhysicsMethod("EvaluateFloorSpinAngularAcceleration");
        Assert.That(accel, Is.Not.Null);

        float omega = 20f * 2f * Mathf.PI;
        float elapsed = 0f;
        const float dt = 0.02f;
        while (elapsed < 120f && Mathf.Abs(omega) > 0.0001f)
        {
            omega += (float)accel!.Invoke(null, [omega, dt])! * dt;
            elapsed += dt;
        }

        Assert.That(omega, Is.EqualTo(0f).Within(0.0001f), "The helper must reach exact rest, not asymptote.");
        Assert.That(elapsed, Is.EqualTo(90f).Within(0.1f), $"20 RPS must reach rest in ~90s, took {elapsed:F1}s.");
    }

    [Test]
    public void MaximumAngularSpeedMatchesSpinCapInRadiansPerSecond()
    {
        float cap = GetPhysicsFloat("MaximumAngularSpeed");
        Assert.That(cap, Is.EqualTo(46.79f * 2f * Mathf.PI).Within(0.001f), "The shared rotational cap must allow 46.79 RPS.");
    }

    [Test]
    public void CornerFrictionGateKeepsTiltedSharpBoxCornerLowGrip()
    {
        MethodInfo gate = GetPhysicsMethod("ShouldUseCubeCornerFriction");
        Vector3 diagonal = Vector3.one.normalized * (20f * 2f * Mathf.PI);
        Vector3 tiltAxis = new Vector3(-1f, 1f, 0f).normalized;
        foreach (float angle in new[] { 20f, 30f })
        {
            Vector3 localUp = Quaternion.AngleAxis(angle, tiltAxis) * Vector3.one.normalized;
            Vector3 cornerClearances = 2f * 0.220784f * new Vector3(
                Mathf.Abs(localUp.x),
                Mathf.Abs(localUp.y),
                Mathf.Abs(localUp.z));
            Assert.That(
                Gate(gate, false, cornerClearances: cornerClearances, localAngular: diagonal),
                Is.True,
                $"a {angle}-degree tilted sharp-box top still has a single supporting corner (adjacent vertex clearances={cornerClearances})");
        }
    }

    [Test]
    public void CornerFrictionGateAcceptsBodyDiagonalSupportAndSpin()
    {
        MethodInfo gate = GetPhysicsMethod("ShouldUseCubeCornerFriction");
        Vector3 support = new(0.4f, 0.4f, 0.4f);
        Vector3 diagonal = Vector3.one.normalized * 125.66f;
        Assert.That(Gate(gate, false, cornerClearances: support, localAngular: diagonal), Is.True, "a sharp-box corner support plus body-diagonal spin is a corner top");
        Assert.That(Gate(gate, true, cornerClearances: support, localAngular: diagonal), Is.True);
    }

    [Test]
    public void CornerFrictionGateCornerClearanceHysteresis()
    {
        MethodInfo gate = GetPhysicsMethod("ShouldUseCubeCornerFriction");
        Vector3 diagonal = Vector3.one.normalized * 10f;
        Assert.That(Gate(gate, false, cornerClearances: new Vector3(0.003f, 0.3f, 0.3f), localAngular: diagonal), Is.False, "a clearance under 4mm must not enter low grip");
        Assert.That(Gate(gate, true, cornerClearances: new Vector3(0.003f, 0.3f, 0.3f), localAngular: diagonal), Is.True, "the same clearance stays low-grip once active");
        Assert.That(Gate(gate, true, cornerClearances: new Vector3(0.001f, 0.3f, 0.3f), localAngular: diagonal), Is.False, "a sub-2mm edge leaves low grip even while active");
    }

    [Test]
    public void CornerFrictionGateRejectsEdgesFacesAndNonDiagonalStates()
    {
        MethodInfo gate = GetPhysicsMethod("ShouldUseCubeCornerFriction");
        Vector3 diagonal = Vector3.one.normalized * 10f;
        Vector3 support = new(0.4f, 0.4f, 0.4f);
        foreach (bool active in new[] { false, true })
        {
            Assert.That(Gate(gate, active, cornerClearances: new Vector3(0.4f, 0.4f, 0f), localAngular: diagonal), Is.False, $"an edge support keeps normal grip (active={active})");
            Assert.That(Gate(gate, active, cornerClearances: new Vector3(0.5f, 0f, 0f), localAngular: diagonal), Is.False, $"a face support keeps normal grip (active={active})");
            Assert.That(Gate(gate, active, cornerClearances: support, localAngular: new Vector3(10f, 0f, 0f)), Is.False, $"spin about a body axis is a tumble, not a top (active={active})");
            Assert.That(Gate(gate, active, cornerClearances: support, localAngular: diagonal, gap: 0.02f), Is.False, $"an airborne cube keeps normal grip (active={active})");
            Assert.That(Gate(gate, active, cornerClearances: support, localAngular: new Vector3(0.02f, 0.02f, 0.02f)), Is.False, $"a nearly stopped top keeps normal grip (active={active})");
        }
    }

    [Test]
    public void CornerFrictionGateTracksSupportGeometryNotWorldUprightness()
    {
        MethodInfo gate = GetPhysicsMethod("ShouldUseCubeCornerFriction");
        Quaternion cornerUp = Quaternion.FromToRotation(Vector3.one.normalized, Vector3.up);
        float worldHalf = 0.220784f;
        float omega = 20f * 2f * Mathf.PI;
        foreach (float angle in new[] { 10f, 20f, 30f })
        {
            Quaternion tilt = Quaternion.AngleAxis(angle, Vector3.right);
            Quaternion rotation = tilt * cornerUp;
            Vector3 localUp = Quaternion.Inverse(rotation) * Vector3.up;
            Vector3 clearances = 2f * worldHalf * new Vector3(
                Mathf.Abs(localUp.x),
                Mathf.Abs(localUp.y),
                Mathf.Abs(localUp.z));
            Vector3 localAngular = Quaternion.Inverse(rotation) * (tilt * Vector3.up * omega);
            Assert.That(
                Gate(gate, false, cornerClearances: clearances, localAngular: localAngular),
                Is.True,
                $"a {angle}-degree tilted sharp-box top must stay low-grip while one corner still supports it (clearances={clearances}, localW={localAngular.normalized})");
        }
    }

    [Test]
    public void SupportPointCentroidReflectsActualHullFeature()
    {
        MethodInfo extent = GetPhysicsMethod("EvaluateSupportExtentWithPoint");
        object shape = CreateRoundedShape(extent);
        Quaternion diagonal = Quaternion.FromToRotation(Vector3.one.normalized, Vector3.up);
        Vector3 support = ExtentSupport(extent, shape, diagonal);
        Assert.That(Mathf.Min(Mathf.Abs(support.x), Mathf.Min(Mathf.Abs(support.y), Mathf.Abs(support.z))), Is.GreaterThan(0.05f), "a corner support keeps all three axes nonzero");

        Quaternion edge = Quaternion.FromToRotation(new Vector3(1f, 1f, 0f).normalized, Vector3.up);
        Vector3 edgeSupport = ExtentSupport(extent, shape, edge);
        Assert.That(Mathf.Abs(edgeSupport.z), Is.LessThan(0.02f), $"an edge support centroid loses the third axis ({edgeSupport})");

        Quaternion face = Quaternion.FromToRotation(Vector3.right, Vector3.down);
        Vector3 faceSupport = ExtentSupport(extent, shape, face);
        Assert.That(Mathf.Abs(faceSupport.y), Is.LessThan(0.02f), $"a face support centroid has no lateral axes ({faceSupport})");
        Assert.That(Mathf.Abs(faceSupport.z), Is.LessThan(0.02f));
    }

    private static object CreateRoundedShape(MethodInfo extent)
    {
        // The native Mesh object cannot exist in managed tests; the vertex data still flows
        // through production's own surface projection and convex shape factory.
        Type environment = GetPluginType("ChromaGLS.Settings.FerrofluidEnvironmentObjects");
        MethodInfo surface = environment.GetMethod(
            "EvaluateSurfacePositionFromDirection",
            BindingFlags.Static | BindingFlags.NonPublic)!;
        Type shapeEnum = GetPluginType("ChromaGLS.Settings.FerrofluidSurfaceShape");
        object rounded = Enum.ToObject(shapeEnum, 1);
        float[] grid = { -0.5f, -0.25f, 0f, 0.25f, 0.5f };
        List<Vector3> vertices = new();
        for (int axis = 0; axis < 3; axis++)
        {
            foreach (float sign in new[] { -1f, 1f })
            {
                for (int i = 0; i < grid.Length; i++)
                {
                    for (int j = 0; j < grid.Length; j++)
                    {
                        Vector3 direction = default;
                        direction[axis] = sign * 0.5f;
                        direction[(axis + 1) % 3] = grid[i];
                        direction[(axis + 2) % 3] = grid[j];
                        vertices.Add((Vector3)surface.Invoke(null, [rounded, direction, 0.48f])!);
                    }
                }
            }
        }

        Type shapeType = GetPluginType("ChromaGLS.Settings.FerrofluidGrabShape");
        return shapeType.GetMethod("ForConvexBox", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, [Vector3.one * 0.275f, vertices.ToArray()])!;
    }

    private static Vector3 ExtentSupport(MethodInfo extent, object shape, Quaternion rotation)
    {
        object[] args = [shape, rotation, Vector3.down, null!];
        extent.Invoke(null, args);
        return (Vector3)args[3]!;
    }

    private static bool Gate(MethodInfo gate, bool active, Vector3? cornerClearances = null, Vector3? localAngular = null, float gap = 0f)
    {
        Vector3 point = cornerClearances ?? new Vector3(0.4f, 0.4f, 0.4f);
        Vector3 omega = localAngular ?? (Vector3.one.normalized * 10f);
        return (bool)gate.Invoke(null, [active, gap, point, omega])!;
    }

    [TestCase(0.02f, 1f)]
    [TestCase(0.02f, -1f)]
    [TestCase(1f / 90f, 1f)]
    [TestCase(1f / 90f, -1f)]
    public void SphereFloorSpinLastsAtLeastHalfCubeTip(float dt, float sign)
    {
        MethodInfo sphere = GetPhysicsMethod("EvaluateSphereFloorSpinAngularAcceleration");
        MethodInfo cube = GetPhysicsMethod("EvaluateCubeFloorSpinAngularAcceleration");
        float sphereTime = TimeToOneRps(sphere, false);
        float cubeTime = TimeToOneRps(cube, true);
        Assert.That(
            sphereTime,
            Is.GreaterThanOrEqualTo(cubeTime * 0.5f),
            $"Sphere spin lasted {sphereTime:F2}s versus cube tip {cubeTime:F2}s.");

        float TimeToOneRps(MethodInfo acceleration, bool cubeTip)
        {
            float omega = sign * 20f * 2f * Mathf.PI;
            float elapsed = 0f;
            while (Mathf.Abs(omega) > 2f * Mathf.PI && elapsed < 120f)
            {
                object[] parameters = cubeTip
                    ? [omega, dt, true]
                    : [omega, dt];
                float change = (float)acceleration.Invoke(null, parameters)!;
                omega += change * dt;
                elapsed += dt;
            }

            Assert.That(Mathf.Abs(omega), Is.LessThanOrEqualTo(2f * Mathf.PI), "Spin must reach the comparison threshold.");
            return elapsed;
        }
    }

    [Test]
    public void SphereFloorSpinKeepsFinishRateAndReducesHighSpeedRate()
    {
        MethodInfo accel = GetPhysicsMethod("EvaluateSphereFloorSpinAngularAcceleration");
        Assert.That(accel, Is.Not.Null, "Sphere twist needs a dedicated angular-acceleration helper.");
        foreach (float rps in new[] { 1f, 2f, 20f })
        {
            float damping = rps == 1f
                ? 0.1875f
                : 0.075f;
            float omega = rps * 2f * Mathf.PI;
            Assert.That(
                (float)accel!.Invoke(null, [omega, 0.02f])!,
                Is.EqualTo(-damping * omega).Within(0.0001f),
                $"{rps} RPS uses the sphere's floor-spin rate");
        }
    }

    [Test]
    public void SphereFloorSpinAddsConstantBrakeBelowOneRps()
    {
        MethodInfo accel = GetPhysicsMethod("EvaluateSphereFloorSpinAngularAcceleration");
        float omega = Mathf.PI;
        float expected = -(0.1875f * omega) - (0.35f * (1f - (omega / (2f * Mathf.PI))));
        Assert.That(
            (float)accel!.Invoke(null, [omega, 0.02f])!,
            Is.EqualTo(expected).Within(0.0001f),
            "Sub-RPS spin retains its existing damping and constant finish brake.");
        float justBelow = (float)accel.Invoke(null, [2f * Mathf.PI * 0.999f, 0.02f])!;
        float atThreshold = (float)accel.Invoke(null, [2f * Mathf.PI, 0.02f])!;
        Assert.That(justBelow, Is.EqualTo(atThreshold).Within(0.01f), "the brake is continuous across the threshold");
    }

    [Test]
    public void SphereFloorSpinIntegratesSignedSpinToExactRest()
    {
        MethodInfo accel = GetPhysicsMethod("EvaluateSphereFloorSpinAngularAcceleration");
        foreach (float sign in new[] { 1f, -1f })
        {
            foreach (float dt in new[] { 0.01f, 0.02f, 0.05f })
            {
                float omega = sign * 2f * Mathf.PI;
                float elapsed = 0f;
                while (elapsed < 12f && omega != 0f)
                {
                    float next = omega + ((float)accel!.Invoke(null, [omega, dt])! * dt);
                    Assert.That(
                        next == 0f || Mathf.Sign(next) == Mathf.Sign(omega) || Mathf.Abs(next) < 0.0005f,
                        $"the brake must not meaningfully reverse spin (sign={sign}, dt={dt}, omega={omega:F6} next={next:F6})");
                    omega = next;
                    elapsed += dt;
                }

                Assert.That(omega, Is.EqualTo(0f), $"1 RPS must finish at exact rest (sign={sign}, dt={dt})");
                Assert.That(elapsed, Is.LessThanOrEqualTo(12f), $"1 RPS took {elapsed:F1}s (sign={sign}, dt={dt})");
            }
        }
    }

    [Test]
    public void SphereFloorSpinMirrorsAndNeverReverses()
    {
        MethodInfo accel = GetPhysicsMethod("EvaluateSphereFloorSpinAngularAcceleration");
        float positive = (float)accel!.Invoke(null, [1.7f, 0.02f])!;
        float negative = (float)accel.Invoke(null, [-1.7f, 0.02f])!;
        Assert.That(negative, Is.EqualTo(-positive).Within(0.00001f), "the finish brake mirrors for negative spin");
        float tiny = (float)accel.Invoke(null, [0.001f, 0.02f])!;
        Assert.That(tiny * 0.02f, Is.EqualTo(-0.001f).Within(0.000001f), "the last step clamps to exact rest");
    }

    private static float GetPhysicsFloat(string name)
    {
        FieldInfo? field = GetPluginType("ChromaGLS.Settings.FerrofluidGrabPhysics")
            .GetField(name, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        Assert.That(field, Is.Not.Null, $"Missing physics constant: {name}");
        return (float)field!.GetRawConstantValue()!;
    }

    private static MethodInfo GetPhysicsMethod(string name)
    {
        return GetPluginType("ChromaGLS.Settings.FerrofluidGrabPhysics")
            .GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new AssertionException($"Missing floor friction method: {name}");
    }

    private static Type GetPluginType(string typeName)
    {
        return Assembly.Load("ChromaGLS").GetType(typeName, throwOnError: false)
            ?? throw new AssertionException($"Missing plugin type: {typeName}");
    }

    [Test]
    public void ContactConstantsMatchRequestedPhysics()
    {
        Assert.That(GetPhysicsFloat("GravityMagnitude"), Is.EqualTo(12.397f).Within(0.0001f), "gravity includes the additional ten-percent increase");
        Assert.That(GetPhysicsFloat("DefaultCubeFaceLandingStrength"), Is.EqualTo(0f).Within(0.0001f));
        Assert.That(GetPhysicsFloat("FloorFriction"), Is.EqualTo(0.15f).Within(0.0001f), "0.15 stays the normalization reference, not the live default");
        Assert.That(GetPhysicsFloat("DefaultFloorFriction"), Is.EqualTo(0.34f).Within(0.0001f));
        Assert.That(GetPhysicsFloat("MaximumCubeFloorFriction"), Is.EqualTo(2f).Within(0.0001f), "the face grip slider supports values up to 2");
        Assert.That(GetPhysicsFloat("DefaultCubeImpactRotationalResistance"), Is.EqualTo(1f).Within(0.0001f));
        Assert.That(GetPhysicsFloat("DefaultCubeImpactMaximumKickSpeed"), Is.EqualTo(2f).Within(0.0001f));
    }

    private static float MaterialFriction(float desired)
        => (float)GetPhysicsMethod("EvaluateCubeFloorMaterialFriction").Invoke(null, [desired])!;

    [Test]
    public void FloorMaterialCoefficientConvertsEffectiveGrip()
    {
        Assert.That(MaterialFriction(0f), Is.EqualTo(0f).Within(0.0001f));
        Assert.That(MaterialFriction(0.125f), Is.EqualTo(0.8333f).Within(0.001f), "legacy minimum reproduces 0.125 against the floor");
        Assert.That(MaterialFriction(0.25f), Is.EqualTo(1.6667f).Within(0.001f), "default doubles the previous grip");
        Assert.That(MaterialFriction(0.5f), Is.EqualTo(3.3333f).Within(0.001f), "0.5 reaches 3.33x the floor");
        Assert.That(MaterialFriction(2f), Is.EqualTo(13.3333f).Within(0.001f), "the slider cap reaches 13.33x the floor");
        Assert.That(MaterialFriction(-1f), Is.EqualTo(0f).Within(0.0001f));
        Assert.That(MaterialFriction(4f), Is.EqualTo(13.3333f).Within(0.001f), "values above the cap clamp");
    }

    private static bool Snap(float gap, float incoming, float resolved, float dt, bool isStay)
        => (bool)GetPhysicsMethod("ShouldSnapFloorContact").Invoke(null, [gap, incoming, resolved, dt, isStay])!;

    private static bool ResolvedSnap(bool restored, float gap, float incoming, float resolved, float dt, bool isStay)
        => (bool)GetPhysicsMethod("ShouldSnapResolvedFloorContact").Invoke(null, [restored, gap, incoming, resolved, dt, isStay])!;

    private static bool TryStepRebound(
        float gap,
        float incoming,
        float dt,
        float restitution,
        out float endGap,
        out float endVerticalVelocity,
        out float reboundSpeed)
    {
        object?[] arguments = [gap, incoming, dt, restitution, 0f, 0f, 0f];
        bool result = (bool)GetPhysicsMethod("TryEvaluateSphereFloorStepRebound").Invoke(null, arguments)!;
        endGap = (float)arguments[4]!;
        endVerticalVelocity = (float)arguments[5]!;
        reboundSpeed = (float)arguments[6]!;
        return result;
    }

    [Test]
    public void FloorSnapOnlyCoversSlopPlusOneStep()
    {
        Assert.That(Snap(0.02f, 0f, 0f, 0.02f, false), Is.False, "a real rotation gap must not teleport");
        Assert.That(Snap(0.02f, 0f, 0f, 0.02f, true), Is.False);
        Assert.That(Snap(0.0015f, 0f, 0f, 0.02f, false), Is.True, "contact slop still snaps");
        Assert.That(Snap(0.0015f, 0f, 0f, 0.02f, true), Is.True);
        Assert.That(Snap(0.5f, -25f, 0f, 0.02f, false), Is.True, "high speed CCD reach must still snap");
        Assert.That(Snap(0.001f, 1f, 0f, 0.02f, false), Is.False, "outgoing bodies never snap down");
        Assert.That(Snap(0.0015f, 0f, -1f, 0.02f, true), Is.False, "stay with downward resolve never snaps");
        Assert.That(Snap(0.004f, -0.15f, 1f, 0.02f, false), Is.True, "entry inside the travel budget snaps");
        Assert.That(Snap(0.0126f, -0.11f, 0f, 1f / 90f, false), Is.False, "fine step gap beyond budget must not snap");
    }

    [Test]
    public void ResolvedFloorSnapPreservesNativeOutgoingBounce()
    {
        Assert.That(ResolvedSnap(false, 0.01f, -3f, 2.5f, 0.02f, false), Is.False, "native outgoing bounce must not snap down");
        Assert.That(ResolvedSnap(true, 0.01f, -1f, 0.85f, 0.02f, false), Is.True, "restored rebound starts at the floor");
        Assert.That(ResolvedSnap(false, 0.0015f, 0f, 0f, 0.02f, true), Is.True, "resting contact slop still snaps");
        Assert.That(ResolvedSnap(false, -0.001f, -0.5f, 0f, 0.02f, true), Is.False, "penetrating stay contact does not snap");
    }

    [Test]
    public void SphereFloorStepReboundUsesTrueSubstepImpactTime()
    {
        float gravity = GetPhysicsFloat("GravityMagnitude");
        const float restitution = 0.85f;

        Assert.That(TryStepRebound(0.02285f, -3.3885f, 1f / 150f, restitution, out float midGap, out float midVelocity, out float midRebound), Is.True);
        float midImpactSpeed = Mathf.Sqrt((3.3885f * 3.3885f) + (2f * gravity * 0.02285f));
        float midTimeToImpact = 2f * 0.02285f / (3.3885f + midImpactSpeed);
        float midRemainingTime = (1f / 150f) - midTimeToImpact;
        Assert.That(midGap, Is.LessThan(0.0005f), "late impact must not bounce in midair");
        Assert.That(midVelocity, Is.EqualTo(midRebound - (gravity * midRemainingTime)).Within(0.00001f));
        float midPeak = midGap + ((midVelocity * midVelocity) / (2f * gravity));
        Assert.That(midPeak, Is.EqualTo((midRebound * midRebound) / (2f * gravity)).Within(0.00001f));

        Assert.That(TryStepRebound(0.002f, -1.70f, 1f / 150f, restitution, out float earlyGap, out float earlyVelocity, out float earlyRebound), Is.True);
        Assert.That(earlyGap, Is.GreaterThan(0.005f), "early impact rises during the remainder of the substep");
        float earlyPeak = earlyGap + ((earlyVelocity * earlyVelocity) / (2f * gravity));
        float initialHeight = 0.002f + ((1.70f * 1.70f) / (2f * gravity));
        Assert.That(earlyPeak, Is.EqualTo(restitution * restitution * initialHeight).Within(0.00001f));
        Assert.That(earlyRebound, Is.GreaterThan(0f));

        Assert.That(TryStepRebound(0.0005f, -0.20f, 0.004f, restitution, out float tinyGap, out _, out float tinyRebound), Is.True);
        Assert.That(tinyGap, Is.GreaterThan(0f));
        float minimumRebound = Mathf.Sqrt(2f * gravity * 0.001f);
        Assert.That(tinyRebound, Is.GreaterThanOrEqualTo(minimumRebound));

        Assert.That(TryStepRebound(0.0005f, -0.10f, 0.004f, restitution, out _, out _, out _), Is.False, "below the minimum rebound speed falls through");
        Assert.That(TryStepRebound(0f, 0f, 0.004f, restitution, out _, out _, out _), Is.False, "resting contact falls through");
        Assert.That(TryStepRebound(0.0005f, 0.20f, 0.004f, restitution, out _, out _, out _), Is.False, "already rising contact falls through");
        Assert.That(TryStepRebound(0.0005f, -0.20f, 0.004f, 0f, out _, out _, out _), Is.False, "zero restitution falls through");
    }
}

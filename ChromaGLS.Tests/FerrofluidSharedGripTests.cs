using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace ChromaGLS.Tests;

[TestFixture]
internal sealed class FerrofluidSharedGripTests
{
    [Test]
    public void GrabTargetFilterRespondsFasterWithDistanceWithoutOvershoot()
    {
        foreach (float deltaTime in new[] { 1f / 240f, 1f / 90f, 0.016f, 1f / 50f, 0.1f })
        {
            float previousFraction = -1f;
            foreach (float distance in new[] { 0.0005f, 0.001f, 0.002f, 0.005f, 0.02f, 0.05f, 0.1f, 0.2f, 0.5f, 1f, 3f })
            {
                Vector3 target = new(distance * 0.6f, distance * 0.3f, -distance * 0.7f);
                Vector3 next = Track(Vector3.zero, target, deltaTime);
                float fraction = next.magnitude / target.magnitude;
                Assert.That(
                    fraction,
                    Is.GreaterThanOrEqualTo(previousFraction - 0.000001f),
                    $"the follow fraction must not shrink as the gap grows (dt={deltaTime}, d={distance})");
                Assert.That(fraction, Is.InRange(0f, 1f), $"the filtered point must stay on the current-to-target segment (dt={deltaTime}, d={distance})");
                previousFraction = fraction;
            }
        }

        float oneMillimeter = Track(Vector3.zero, new Vector3(0.001f, 0f, 0f), 0.016f).x / 0.001f;
        float twoMillimeters = Track(Vector3.zero, new Vector3(0.002f, 0f, 0f), 0.016f).x / 0.002f;
        float fiveCentimeters = Track(Vector3.zero, new Vector3(0.05f, 0f, 0f), 0.016f).x / 0.05f;
        float halfMeter = Track(Vector3.zero, new Vector3(0.5f, 0f, 0f), 0.016f).x / 0.5f;
        float halfMeterFastFrame = Track(Vector3.zero, new Vector3(0.5f, 0f, 0f), 1f / 120f).x / 0.5f;
        float threeMetersFastFrame = Track(Vector3.zero, new Vector3(3f, 0f, 0f), 1f / 120f).x / 3f;
        Assert.That(oneMillimeter, Is.LessThan(0.02f), "a 1mm gap must barely move in one 16ms frame");
        Assert.That(twoMillimeters, Is.LessThan(0.03f), "a 2mm gap must barely move in one 16ms frame");
        Assert.That(fiveCentimeters, Is.EqualTo(0.5f).Within(0.001f), "a 5cm gap must close halfway in 16ms");
        Assert.That(halfMeter, Is.GreaterThan(0.99f), "a 0.5m gap must snap almost immediately in 16ms");
        Assert.That(halfMeterFastFrame, Is.GreaterThan(0.95f), "a 0.5m gap must close nearly fully at 120Hz");
        Assert.That(threeMetersFastFrame, Is.GreaterThan(0.999f), "a 3m gap must effectively snap at 120Hz");

        // Iterating toward a fixed target never jumps past it regardless of step size.
        foreach (float deltaTime in new[] { 1f / 240f, 1f / 90f, 0.05f, 0.2f })
        {
            Vector3 target = new(0.05f, 0.02f, -0.03f);
            Vector3 current = Vector3.zero;
            for (int step = 0; step < 200; step++)
            {
                current = Track(current, target, deltaTime);
                Assert.That(
                    Vector3.Dot(current, target),
                    Is.GreaterThanOrEqualTo(-0.000001f),
                    "the filter must not move backwards past the start");
                Assert.That(
                    Vector3.Dot(target - current, target),
                    Is.GreaterThanOrEqualTo(-0.000001f),
                    "the filter must not overshoot the target");
            }
        }
    }

    [Test]
    public void GrabTargetFilterIsDeterministicAndIgnoresNonPositiveDeltaTime()
    {
        Vector3 current = new(0.1f, -0.2f, 0.3f);
        Vector3 target = new(-0.5f, 0.4f, 0.05f);
        Assert.That(Track(current, target, 0f), Is.EqualTo(current), "a zero step must leave the filter output unchanged");
        Assert.That(Track(current, target, -0.01f), Is.EqualTo(current), "a negative step must leave the filter output unchanged");

        // The same input sequence must reproduce bit-for-bit; the held path depends on it.
        float deltaTime = 1f / 90f;
        Vector3 first = new(0.3f, 0f, 0f);
        Vector3 second = first;
        for (int step = 0; step < 60; step++)
        {
            Vector3 aim = new(Mathf.Sin(step * 0.31f) * 0.05f, step * 0.001f, -0.02f);
            first = Track(first, aim, deltaTime);
        }

        for (int step = 0; step < 60; step++)
        {
            Vector3 aim = new(Mathf.Sin(step * 0.31f) * 0.05f, step * 0.001f, -0.02f);
            second = Track(second, aim, deltaTime);
        }

        Assert.That(second, Is.EqualTo(first), "repeating a sampled path must reproduce the identical filtered output");
    }

    [Test]
    public void GrabTargetFilterSuppressesTremorButSettlesLargeGapsFast()
    {
        float deltaTime = 1f / 90f;

        foreach (float frequency in new[] { 8f, 12f })
        {
            Vector3 filtered = Vector3.zero;
            float peak = 0f;
            int warmupSteps = 90;
            int measuredSteps = 180;
            for (int step = 0; step < warmupSteps + measuredSteps; step++)
            {
                float tremor = Mathf.Sin((step * deltaTime) * Mathf.PI * 2f * frequency) * 0.0005f;
                filtered = Track(filtered, Vector3.right * tremor, deltaTime);
                if (step >= warmupSteps)
                    peak = Mathf.Max(peak, Mathf.Abs(filtered.x));
            }

            Assert.That(
                peak,
                Is.LessThan(0.0001f),
                $"{frequency}Hz tremor of 0.5mm must attenuate below 0.1mm instead of wobbling the held body");
        }

        Vector3 halfMeter = new(0.5f, 0f, 0f);
        Vector3 halfMeterStep = Track(Vector3.zero, halfMeter, 0.016f);
        Assert.That(
            (halfMeter - halfMeterStep).magnitude,
            Is.LessThan(0.005f),
            "a 0.5m jump must close more than 99% in one 16ms step");

        Vector3 fastJump = new(0.2f, 0f, 0f);
        float fastFrameFraction = Track(Vector3.zero, fastJump, 1f / 120f).x / fastJump.x;
        float sixteenMillisecondFraction = Track(Vector3.zero, fastJump, 0.016f).x / fastJump.x;
        Assert.That(fastFrameFraction, Is.GreaterThan(0.75f), "a 0.2m jump must close more than 75% in one 120Hz step");
        Assert.That(sixteenMillisecondFraction, Is.GreaterThan(0.9f), "a 0.2m jump must close more than 90% in one 16ms step");
    }

    [Test]
    public void GrabTargetFilterFollowsConstantVelocityWithBoundedLag()
    {
        float deltaTime = 1f / 90f;
        float halfSpeedLag = 0f;
        float fullSpeedLag = 0f;
        foreach (float speed in new[] { 0.5f, 1f })
        {
            Vector3 filtered = Vector3.zero;
            Vector3 target = Vector3.zero;
            float lagAtStartOfSettle = float.MaxValue;
            float lag = 0f;
            for (int step = 0; step < 180; step++)
            {
                target += new Vector3(speed * deltaTime, 0f, 0f);
                filtered = Track(filtered, target, deltaTime);
                lag = (target - filtered).magnitude;
                if (step == 90)
                    lagAtStartOfSettle = lag;
            }

            if (speed < 1f)
                halfSpeedLag = lag;
            else
                fullSpeedLag = lag;

            Assert.That(
                lag,
                Is.LessThan(0.04f),
                $"a held object tracking a steady {speed}m/s hand must keep a bounded lag below 4cm");
            Assert.That(
                Mathf.Abs(lag - lagAtStartOfSettle),
                Is.LessThan(0.005f),
                $"the lag for a steady {speed}m/s hand must converge instead of drifting forever");
            Assert.That(
                target.x - lag,
                Is.GreaterThan(target.x * 0.9f),
                "the filtered point must actually follow the moving target");
        }

        Assert.That(halfSpeedLag, Is.LessThan(fullSpeedLag), "a 0.5m/s sweep must lag less than a 1m/s sweep");
    }

    [Test]
    public void SecondaryGripTorqueIsTangentialRestoringAndInertiaAware()
    {
        Vector3 lever = new(0f, 0f, 0.4f);
        Vector3 error = new(0.03f, 0f, 0.02f);
        Vector3 inertia = new(0.01f, 0.01f, 0.01f);
        Quaternion bodyRotation = Quaternion.Euler(10f, 40f, -20f);
        Quaternion inertiaRotation = Quaternion.Euler(5f, -15f, 30f);

        Vector3 torque = SecondaryTorque(
            lever, error, Vector3.zero, Vector3.zero,
            inertia, bodyRotation, inertiaRotation, 1f / 90f, 0.1f);

        Assert.That(torque.magnitude, Is.GreaterThan(0f), "a tangential grip mismatch must produce restoring torque");
        Assert.That(
            Vector3.Dot(torque, lever),
            Is.EqualTo(0f).Within(0.000001f),
            "the second grip must never torque along the grip-to-grip line; twist stays free");
        Assert.That(
            Vector3.Dot(torque, Vector3.Cross(lever, error)),
            Is.GreaterThan(0f),
            "the torque must rotate the secondary anchor toward its own target");

        // The same geometric error produces proportionally more torque on a heavier body:
        // the effective mass at the lever scales with the inertia tensor, not a fixed body mass.
        Vector3 heavier = inertia * 4f;
        Vector3 heavierTorque = SecondaryTorque(
            lever, error, Vector3.zero, Vector3.zero,
            heavier, bodyRotation, inertiaRotation, 1f / 90f, 0.1f);
        Assert.That(
            heavierTorque.magnitude / torque.magnitude,
            Is.EqualTo(4f).Within(0.001f),
            "the implicit solver must scale with actual lever inertia, not a shared constant mass");
    }

    [Test]
    public void SecondaryGripTorqueCannotOvershootVelocityAndRespectsForceClamp()
    {
        // Opposite-face sphere grip: a stiff 6Hz spring at 50Hz must not throw the point past
        // its own target velocity inside one step (the failure mode of the explicit gain).
        float deltaTime = 1f / 50f;
        float frequency = 6f;
        Vector3 lever = new(0f, 0f, 0.275f);
        Vector3 inertia = Vector3.one * 0.002f;
        Vector3 targetVelocity = new(1.5f, 0f, 0f);
        Vector3 torque = SecondaryTorque(
            lever, Vector3.zero, targetVelocity, Vector3.zero,
            inertia, Quaternion.identity, Quaternion.identity, deltaTime, 0.1f, frequency);

        Quaternion frame = Quaternion.identity;
        Vector3 localTorque = Quaternion.Inverse(frame) * torque;
        Vector3 inverseInertia = new(1f / inertia.x, 1f / inertia.y, 1f / inertia.z);
        Vector3 deltaOmega = frame * (Vector3.Scale(inverseInertia, localTorque) * deltaTime);
        Vector3 deltaPointVelocity = Vector3.Cross(deltaOmega, lever);
        Assert.That(
            Vector3.Dot(deltaPointVelocity, targetVelocity),
            Is.GreaterThan(0f),
            "the damped step must move the grip point toward the target velocity");
        Assert.That(
            deltaPointVelocity.magnitude,
            Is.LessThan(targetVelocity.magnitude),
            "one implicit step must not overshoot the full velocity correction");
        Assert.That(
            Vector3.Dot(torque, lever),
            Is.EqualTo(0f).Within(0.000001f));

        // A huge residual is clamped at the shared acceleration cap, expressed at the lever.
        Vector3 wildTorque = SecondaryTorque(
            lever, new Vector3(50f, 40f, 0f), Vector3.zero, Vector3.zero,
            inertia, Quaternion.identity, Quaternion.identity, deltaTime, 0.1f, frequency);
        Assert.That(
            wildTorque.magnitude,
            Is.LessThanOrEqualTo(lever.magnitude * 0.1f * 200f + 0.0001f),
            "the grip force is clamped by the shared grab-acceleration cap at the actual lever");

        // No mismatch along the free axes: zero error with matching velocities means zero torque,
        // and an error purely along the grip line never produces a correction.
        Assert.That(
            SecondaryTorque(lever, Vector3.zero, targetVelocity, targetVelocity,
                inertia, Quaternion.identity, Quaternion.identity, deltaTime, 0.1f),
            Is.EqualTo(Vector3.zero));
        Assert.That(
            SecondaryTorque(lever, lever, Vector3.zero, Vector3.zero,
                inertia, Quaternion.identity, Quaternion.identity, deltaTime, 0.1f),
            Is.EqualTo(Vector3.zero),
            "mismatch along the grip-to-grip line is deliberately ignored");
        Assert.That(
            SecondaryTorque(Vector3.zero, Vector3.one, Vector3.zero, Vector3.zero,
                inertia, Quaternion.identity, Quaternion.identity, deltaTime, 0.1f),
            Is.EqualTo(Vector3.zero),
            "coincident grips have no lever and stay free");
    }

    [Test]
    public void GrabOwnershipSharesOneTargetBetweenTwoHands()
    {
        object ownership = CreateOwnership();
        MethodInfo tryAcquire = OwnershipMethod(ownership, "TryAcquire");
        MethodInfo ownerOf = OwnershipMethod(ownership, "OwnerOf");
        MethodInfo secondaryOwnerOf = OwnershipMethod(ownership, "SecondaryOwnerOf");
        MethodInfo heldTarget = OwnershipMethod(ownership, "HeldTarget");

        object leftHand = new();
        object rightHand = new();
        object thirdHand = new();
        object cube = new();
        object sphere = new();

        Assert.That((bool)tryAcquire.Invoke(ownership, [leftHand, cube])!, Is.True);
        Assert.That((bool)tryAcquire.Invoke(ownership, [leftHand, sphere])!, Is.False, "one hand cannot hold two targets");
        Assert.That((bool)tryAcquire.Invoke(ownership, [rightHand, cube])!, Is.True, "the second hand must be able to grip the already-held object");
        Assert.That(ownerOf.Invoke(ownership, [cube])!, Is.SameAs(leftHand), "the first hand to grab stays primary");
        Assert.That(secondaryOwnerOf.Invoke(ownership, [cube])!, Is.SameAs(rightHand), "the second hand on the same target is the secondary grip");
        Assert.That(secondaryOwnerOf.Invoke(ownership, [sphere])!, Is.Null, "an unheld target has no secondary owner");
        Assert.That(heldTarget.Invoke(ownership, [leftHand])!, Is.SameAs(cube));
        Assert.That(heldTarget.Invoke(ownership, [rightHand])!, Is.SameAs(cube));
        Assert.That((bool)tryAcquire.Invoke(ownership, [thirdHand, cube])!, Is.False, "both slots are taken by the shared target, so a third hand is denied");
        Assert.That((bool)tryAcquire.Invoke(ownership, [thirdHand, sphere])!, Is.False, "a third hand cannot grab a different target while both slots are full");
    }

    [Test]
    public void GrabOwnershipReleaseHandKeepsAndPromotesTheSharedGrip()
    {
        object ownership = CreateOwnership();
        MethodInfo tryAcquire = OwnershipMethod(ownership, "TryAcquire");
        MethodInfo ownerOf = OwnershipMethod(ownership, "OwnerOf");
        MethodInfo secondaryOwnerOf = OwnershipMethod(ownership, "SecondaryOwnerOf");
        MethodInfo releaseHand = OwnershipMethod(ownership, "ReleaseHand");

        object leftHand = new();
        object rightHand = new();
        object thirdHand = new();
        object cube = new();

        tryAcquire.Invoke(ownership, [leftHand, cube]);
        tryAcquire.Invoke(ownership, [rightHand, cube]);

        // Releasing the secondary grip leaves the primary untouched.
        object? released = releaseHand.Invoke(ownership, [rightHand]);
        Assert.That(released, Is.SameAs(cube));
        Assert.That(ownerOf.Invoke(ownership, [cube])!, Is.SameAs(leftHand), "releasing the second grip must keep the first hand primary");
        Assert.That(secondaryOwnerOf.Invoke(ownership, [cube])!, Is.Null);

        // The freed slot can be re-acquired, and the older grip remains primary.
        Assert.That((bool)tryAcquire.Invoke(ownership, [rightHand, cube])!, Is.True);
        Assert.That(ownerOf.Invoke(ownership, [cube])!, Is.SameAs(leftHand));
        Assert.That(secondaryOwnerOf.Invoke(ownership, [cube])!, Is.SameAs(rightHand));

        // Releasing the primary promotes the remaining grip to primary.
        releaseHand.Invoke(ownership, [leftHand]);
        Assert.That(ownerOf.Invoke(ownership, [cube])!, Is.SameAs(rightHand), "the surviving grip must become primary when the first hand releases");
        Assert.That(secondaryOwnerOf.Invoke(ownership, [cube])!, Is.Null);

        // A new grip joins as secondary behind the promoted owner.
        Assert.That((bool)tryAcquire.Invoke(ownership, [thirdHand, cube])!, Is.True);
        Assert.That(ownerOf.Invoke(ownership, [cube])!, Is.SameAs(rightHand));
        Assert.That(secondaryOwnerOf.Invoke(ownership, [cube])!, Is.SameAs(thirdHand));
    }

    [Test]
    public void GrabOwnershipReleaseTargetDropsEveryGripOnTheObject()
    {
        object ownership = CreateOwnership();
        MethodInfo tryAcquire = OwnershipMethod(ownership, "TryAcquire");
        MethodInfo ownerOf = OwnershipMethod(ownership, "OwnerOf");
        MethodInfo heldTarget = OwnershipMethod(ownership, "HeldTarget");
        MethodInfo releaseTarget = OwnershipMethod(ownership, "ReleaseTarget");

        object leftHand = new();
        object rightHand = new();
        object cube = new();

        tryAcquire.Invoke(ownership, [leftHand, cube]);
        tryAcquire.Invoke(ownership, [rightHand, cube]);

        releaseTarget.Invoke(ownership, [cube]);
        Assert.That(ownerOf.Invoke(ownership, [cube])!, Is.Null, "object cleanup must release both hands");
        Assert.That(heldTarget.Invoke(ownership, [leftHand])!, Is.Null);
        Assert.That(heldTarget.Invoke(ownership, [rightHand])!, Is.Null);
        Assert.That((bool)tryAcquire.Invoke(ownership, [leftHand, cube])!, Is.True, "a fully released target can be grabbed again");
    }

    private static Vector3 Track(Vector3 current, Vector3 target, float deltaTime)
    {
        MethodInfo track = GetPluginType("ChromaGLS.Settings.FerrofluidGrabPhysics")
            .GetMethod("TrackGrabTarget", BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new AssertionException("Missing grab method: TrackGrabTarget");
        return (Vector3)track.Invoke(null, [current, target, deltaTime])!;
    }

    private static Vector3 SecondaryTorque(
        Vector3 lever,
        Vector3 error,
        Vector3 targetVelocity,
        Vector3 pointVelocity,
        Vector3 inertiaTensor,
        Quaternion bodyRotation,
        Quaternion inertiaTensorRotation,
        float deltaTime,
        float mass,
        float frequency = 6f)
    {
        MethodInfo torque = GetPluginType("ChromaGLS.Settings.FerrofluidGrabPhysics")
            .GetMethod("EvaluateSecondaryGripTorque", BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new AssertionException("Missing grab method: EvaluateSecondaryGripTorque");
        return (Vector3)torque.Invoke(
            null,
            [lever, error, targetVelocity, pointVelocity, inertiaTensor, bodyRotation, inertiaTensorRotation, deltaTime, mass, frequency])!;
    }

    private static object CreateOwnership()
    {
        return Activator.CreateInstance(
            GetPluginType("ChromaGLS.Settings.FerrofluidGrabOwnership"),
            nonPublic: true)!;
    }

    private static MethodInfo OwnershipMethod(object ownership, string name)
    {
        return ownership.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new AssertionException($"Missing ownership method: {name}");
    }

    private static Type GetPluginType(string typeName)
    {
        return Assembly.Load("ChromaGLS").GetType(typeName, throwOnError: false)
            ?? throw new AssertionException($"Missing plugin type: {typeName}");
    }
}

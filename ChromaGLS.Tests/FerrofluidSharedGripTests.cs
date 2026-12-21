using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace ChromaGLS.Tests;

[TestFixture]
internal sealed class FerrofluidSharedGripTests
{
    [Test]
    public void GrabTargetFilterRespondsProportionallyToDistanceWithoutOvershoot()
    {
        foreach (float deltaTime in new[] { 1f / 240f, 1f / 90f, 1f / 50f, 0.1f })
        {
            float expectedFraction = deltaTime < 0.032f
                ? deltaTime / (2f * 0.032f)
                : 1f - (0.032f / (2f * deltaTime));
            foreach (float distance in new[] { 0.0005f, 0.001f, 0.002f, 0.005f, 0.02f, 0.04f, 0.08f, 0.2f, 0.5f, 1f })
            {
                Vector3 target = new(distance * 0.6f, distance * 0.3f, -distance * 0.7f);
                Vector3 next = Track(CreateHistory(), Vector3.zero, target, deltaTime, deltaTime);
                float fraction = next.magnitude / target.magnitude;
                Assert.That(fraction, Is.EqualTo(expectedFraction).Within(0.000001f), $"dt={deltaTime}, distance={distance}");
                Assert.That(fraction, Is.InRange(0f, 1f), $"the filtered point must stay on the current-to-target segment (dt={deltaTime}, d={distance})");
            }
        }

        // Iterating toward a fixed target never jumps past it regardless of step size.
        foreach (float deltaTime in new[] { 1f / 240f, 1f / 90f, 0.05f, 0.2f })
        {
            Vector3 target = new(0.05f, 0.02f, -0.03f);
            object history = CreateHistory();
            for (int step = 0; step < 200; step++)
            {
                Vector3 current = Track(history, Vector3.zero, target, (step + 1) * deltaTime, deltaTime);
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
        Assert.That(Vector3.Distance(Track(CreateHistory(), current, target, 0f, 0f), current), Is.LessThan(0.000001f));
        Assert.That(Vector3.Distance(Track(CreateHistory(), current, target, 0f, -0.01f), current), Is.LessThan(0.000001f));

        // The same input sequence must reproduce bit-for-bit; the held path depends on it.
        float deltaTime = 1f / 90f;
        Vector3 initial = new(0.3f, 0f, 0f);
        object first = CreateHistory();
        object second = CreateHistory();
        for (int step = 0; step < 60; step++)
        {
            Vector3 aim = new(Mathf.Sin(step * 0.31f) * 0.05f, step * 0.001f, -0.02f);
            float stamp = (step + 1) * deltaTime;
            Assert.That(
                Track(second, initial, aim, stamp, deltaTime),
                Is.EqualTo(Track(first, initial, aim, stamp, deltaTime)));
        }
    }

    [Test]
    public void GrabTargetFilterSuppressesTremorButSettlesLargeGapsFast()
    {
        float deltaTime = 1f / 90f;

        foreach ((float frequency, float maximumPeak) in new[] { (8f, 0.00045f), (12f, 0.00038f), (30f, 0.0001f) })
        {
            object history = CreateHistory();
            float peak = 0f;
            int warmupSteps = 90;
            int measuredSteps = 180;
            for (int step = 0; step < warmupSteps + measuredSteps; step++)
            {
                float tremor = Mathf.Sin((step * deltaTime) * Mathf.PI * 2f * frequency) * 0.0005f;
                Vector3 filtered = Track(history, Vector3.zero, Vector3.right * tremor, step * deltaTime, deltaTime);
                if (step >= warmupSteps)
                    peak = Mathf.Max(peak, Mathf.Abs(filtered.x));
            }

            Assert.That(
                peak,
                Is.LessThan(maximumPeak),
                $"the 32 ms window must reduce {frequency}Hz jitter from its 0.5mm input amplitude");
        }

        // Once a deliberate step has filled the window, the full move reaches the target.
        Vector3 gap = new(0.1f, 0f, 0f);
        object stepHistory = CreateHistory();
        Track(stepHistory, Vector3.zero, gap, 0f, 0f);
        Vector3 caught = Track(stepHistory, gap, gap, 0.032f, 0.032f);
        Assert.That(
            (gap - caught).magnitude,
            Is.LessThan(0.000001f));
    }

    [Test]
    public void GrabTargetFilterFollowsConstantVelocityWithBoundedLag()
    {
        float deltaTime = 1f / 90f;
        foreach (float speed in new[] { 0.5f, 1f })
        {
            object history = CreateHistory();
            Vector3 target = Vector3.zero;
            float lagAtStartOfSettle = float.MaxValue;
            float lag = 0f;
            for (int step = 0; step < 180; step++)
            {
                target += new Vector3(speed * deltaTime, 0f, 0f);
                Vector3 filtered = Track(history, Vector3.zero, target, (step + 1) * deltaTime, deltaTime);
                lag = (target - filtered).magnitude;
                if (step == 90)
                    lagAtStartOfSettle = lag;
            }

            Assert.That(
                lag,
                Is.EqualTo(speed * 0.016f).Within(0.00001f),
                $"a steady {speed}m/s hand must lag by exactly half of the averaging window");
            Assert.That(
                Mathf.Abs(lag - lagAtStartOfSettle),
                Is.LessThan(0.01f),
                $"the lag for a steady {speed}m/s hand must converge instead of drifting forever");
            Assert.That(
                target.x - lag,
                Is.GreaterThan(target.x * 0.9f),
                "the filtered point must actually follow the moving target");
        }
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
    public void GrabReleaseWaits32MillisecondsPerHandAndSurvivesPromotion()
    {
        object ownership = CreateOwnership();
        MethodInfo tryAcquire = OwnershipMethod(ownership, "TryAcquire");
        MethodInfo observeTrigger = OwnershipMethod(ownership, "ObserveTrigger");
        MethodInfo isReleaseDue = OwnershipMethod(ownership, "IsReleaseDue");
        MethodInfo releaseHand = OwnershipMethod(ownership, "ReleaseHand");
        object primary = new();
        object secondary = new();
        object target = new();
        tryAcquire.Invoke(ownership, [primary, target]);
        tryAcquire.Invoke(ownership, [secondary, target]);

        observeTrigger.Invoke(ownership, [primary, true, 0f, 1f]);
        observeTrigger.Invoke(ownership, [primary, true, 0f, 1.015f]);
        observeTrigger.Invoke(ownership, [secondary, true, 0f, 1.02f]);
        Assert.That(isReleaseDue.Invoke(ownership, [primary, 1.031f]), Is.False);
        Assert.That(isReleaseDue.Invoke(ownership, [primary, 1.032f]), Is.True);
        Assert.That(isReleaseDue.Invoke(ownership, [secondary, 1.032f]), Is.False);
        releaseHand.Invoke(ownership, [primary]);
        Assert.That(isReleaseDue.Invoke(ownership, [secondary, 1.053f]), Is.True);

        observeTrigger.Invoke(ownership, [secondary, true, 1f, 1.03f]);
        Assert.That(isReleaseDue.Invoke(ownership, [secondary, 1.053f]), Is.False);
        observeTrigger.Invoke(ownership, [secondary, false, 1f, 1.04f]);
        Assert.That(isReleaseDue.Invoke(ownership, [secondary, 1.04f]), Is.True);
        releaseHand.Invoke(ownership, [secondary]);
        tryAcquire.Invoke(ownership, [secondary, target]);
        Assert.That(isReleaseDue.Invoke(ownership, [secondary, 2f]), Is.False);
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

    private static object CreateHistory()
    {
        return Activator.CreateInstance(GetPluginType("ChromaGLS.Settings.FerrofluidGrabTargetHistory"), true)!;
    }

    private static Vector3 Track(object history, Vector3 initial, Vector3 target, float stamp, float deltaTime)
    {
        MethodInfo track = history.GetType().GetMethod("RecordAverage", BindingFlags.Instance | BindingFlags.NonPublic)!;
        return (Vector3)track.Invoke(history, [initial, target, stamp, deltaTime])!;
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

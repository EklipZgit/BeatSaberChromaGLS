using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace ChromaGLS.Tests;

[TestFixture]
internal sealed class FerrofluidSharedGripTargetTests
{
    [TestCase(0.05f)]
    [TestCase(0.5f)]
    [TestCase(2f)]
    public void SharedTargetsKeepTheRigidSpanAndHandMidpoint(float separation)
    {
        Vector3 middle = new(0.2f, 1.5f, -0.3f);
        Vector3 lever = Vector3.right * 0.5f;
        (Vector3 primary, Vector3 secondary) = Project(
            middle - Vector3.right * separation * 0.5f,
            middle + Vector3.right * separation * 0.5f,
            lever);
        Near((primary + secondary) * 0.5f, middle);
        Near(secondary - primary, lever);
    }

    [Test]
    public void SpreadingHandsDoesNotDriveEitherRigidGripWhenTheirMidpointIsStill()
    {
        Vector3 lever = Vector3.right * 0.5f;
        (Vector3 firstPrimary, Vector3 firstSecondary) = Project(-lever * 0.5f, lever * 0.5f, lever);
        (Vector3 finalPrimary, Vector3 finalSecondary) = Project(-lever * 3f, lever * 3f, lever);
        Near(finalPrimary, firstPrimary);
        Near(finalSecondary, firstSecondary);
    }

    [Test]
    public void SharedTranslationStillMovesBothTargets()
    {
        Vector3 lever = new(0.3f, 0.4f, 0f);
        Vector3 shift = new(0.4f, -0.2f, 0.7f);
        (Vector3 originalPrimary, Vector3 originalSecondary) = Project(Vector3.zero, lever, lever);
        (Vector3 primary, Vector3 secondary) = Project(shift, lever + shift, lever);
        Near(primary, originalPrimary + shift);
        Near(secondary, originalSecondary + shift);
    }

    [Test]
    public void CoincidentHandsKeepTheActualGripDirection()
    {
        Vector3 middle = new(0.2f, 1.5f, -0.3f);
        Vector3 lever = new(0.3f, 0.4f, 0f);
        (Vector3 primary, Vector3 secondary) = Project(middle, middle, lever);
        Near(primary, middle - lever * 0.5f);
        Near(secondary, middle + lever * 0.5f);
    }

    [Test]
    public void CoincidentBodyAnchorsGiveBothHandsSharedTranslation()
    {
        Vector3 first = new(-1f, 0.3f, 0.5f);
        Vector3 second = new(1f, 1.3f, -0.5f);
        (Vector3 primary, Vector3 secondary) = Project(first, second, Vector3.zero);
        Near(primary, (first + second) * 0.5f);
        Near(secondary, primary);
    }

    [Test]
    public void SwappingHandsSwapsTheirProjectedTargets()
    {
        Vector3 first = new(-1f, 0.3f, 0.5f);
        Vector3 second = new(1f, 1.3f, -0.5f);
        Vector3 lever = new(0.3f, 0.4f, 0f);
        (Vector3 primary, Vector3 secondary) = Project(first, second, lever);
        (Vector3 swappedPrimary, Vector3 swappedSecondary) = Project(second, first, -lever);
        Near(primary, swappedSecondary);
        Near(secondary, swappedPrimary);
    }

    private static (Vector3 Primary, Vector3 Secondary) Project(Vector3 primary, Vector3 secondary, Vector3 lever)
    {
        MethodInfo method = Assembly.Load("ChromaGLS").GetType("ChromaGLS.Settings.FerrofluidGrabPhysics")!
            .GetMethod("ProjectSharedGrabTargets", BindingFlags.Static | BindingFlags.NonPublic)!;
        Assert.That(method, Is.Not.Null, "Shared grips need a rigid-span projection.");
        object[] arguments = [primary, secondary, lever, Vector3.zero, Vector3.zero];
        method.Invoke(null, arguments);
        return ((Vector3)arguments[3], (Vector3)arguments[4]);
    }

    private static void Near(Vector3 actual, Vector3 expected)
        => Assert.That(Vector3.Distance(actual, expected), Is.LessThan(0.00001f));
}

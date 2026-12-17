using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace ChromaGLS.Tests;

[TestFixture]
internal sealed class FerrofluidSecondaryPointerTests
{
    private static readonly Type ControllerType = GetPluginType("ChromaGLS.Settings.FerrofluidMagnetController");
    private static readonly Type ResourcesType = GetPluginType("ChromaGLS.Settings.FerrofluidGpuResources");

    [Test]
    public void FadeDistanceConstantIsHalfAMeter()
    {
        FieldInfo field = ControllerType.GetField("SecondaryPointerFadeDistance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new AssertionException("Missing SecondaryPointerFadeDistance constant");
        Assert.That((float)field.GetRawConstantValue()!, Is.EqualTo(0.5f));
    }

    [Test]
    public void RayThroughCenterFadesFullyIn()
    {
        float fade = TargetFade(Vector3.zero, Vector3.forward, new Vector3(0f, 0f, 2f), 0.5f);
        Assert.That(fade, Is.EqualTo(1f).Within(0.0001f));
    }

    [Test]
    public void RayTangentToOuterSphereFadesFullyIn()
    {
        float fade = TargetFade(Vector3.zero, Vector3.forward, new Vector3(0.5f, 0f, 2f), 0.5f);
        Assert.That(fade, Is.EqualTo(1f).Within(0.0001f), "the tangent ray is already inside the outer sphere");
    }

    [Test]
    public void RayHalfwayThroughFadeBandFadesToOneHalf()
    {
        float fade = TargetFade(Vector3.zero, Vector3.forward, new Vector3(0.75f, 0f, 2f), 0.5f);
        Assert.That(fade, Is.EqualTo(0.5f).Within(0.001f), "the smoothstep midpoint sits exactly half a meter past the outer sphere");
    }

    [Test]
    public void FadeDecreasesMonotonicallyThroughTheBand()
    {
        float previous = 1f;
        for (float perpendicular = 0.5f; perpendicular <= 1.0f; perpendicular += 0.05f)
        {
            float fade = TargetFade(Vector3.zero, Vector3.forward, new Vector3(perpendicular, 0f, 2f), 0.5f);
            Assert.That(fade, Is.LessThanOrEqualTo(previous + 0.0001f), $"fade must not increase at perpendicular {perpendicular:F2}");
            previous = fade;
        }
    }

    [Test]
    public void RayAtAndBeyondFadeBoundaryStaysInvisible()
    {
        float boundary = TargetFade(Vector3.zero, Vector3.forward, new Vector3(1.0f, 0f, 2f), 0.5f);
        Assert.That(boundary, Is.EqualTo(0f).Within(0.0001f), "outer radius plus half a meter is the exact cutoff");
        float beyond = TargetFade(Vector3.zero, Vector3.forward, new Vector3(1.1f, 0f, 2f), 0.5f);
        Assert.That(beyond, Is.EqualTo(0f).Within(0.0001f));
    }

    [Test]
    public void RayPointingAwayStaysInvisibleEvenWhenClose()
    {
        float fade = TargetFade(Vector3.zero, new Vector3(0f, 0f, -1f), new Vector3(0f, 0f, 0.6f), 0.5f);
        Assert.That(fade, Is.EqualTo(0f), "a target behind the hand never fades the beam in");
    }

    [Test]
    public void FadeApproachesZeroSmoothlyNearNinetyDegrees()
    {
        float shallow = TargetFade(Vector3.zero, Vector3.forward, new Vector3(0.5f, 0f, 0.001f), 0.5f);
        Assert.That(shallow, Is.LessThan(0.01f), "the forward cone keeps a perpendicular target invisible");
        float stronger = TargetFade(Vector3.zero, Vector3.forward, new Vector3(0.5f, 0f, 0.06f), 0.5f);
        Assert.That(stronger, Is.GreaterThan(shallow), "rotating towards the target increases the fade smoothly");
        Assert.That(stronger, Is.LessThan(0.5f), "a still-shallow aim never pops to full opacity");
        float diagonal = TargetFade(Vector3.zero, Vector3.forward, new Vector3(0.5f, 0f, 0.5f), 0.5f);
        Assert.That(diagonal, Is.EqualTo(1f).Within(0.0001f), "a forward-aimed ray inside the outer sphere is fully faded in");
    }

    [Test]
    public void DegenerateRaysReturnZeroWithoutNaN()
    {
        float zeroDirection = TargetFade(Vector3.zero, Vector3.zero, new Vector3(0f, 0f, 2f), 0.5f);
        Assert.That(zeroDirection, Is.EqualTo(0f));
        Assert.That(float.IsNaN(zeroDirection), Is.False);
        float atCenter = TargetFade(Vector3.zero, Vector3.forward, Vector3.zero, 0.5f);
        Assert.That(atCenter, Is.EqualTo(0f));
        Assert.That(float.IsNaN(atCenter), Is.False);
    }

    [Test]
    public void MultiTargetFadeReturnsMaximumAcrossToys()
    {
        Vector4[] targets =
        [
            new Vector4(1.1f, 0f, 2f, 0.5f),
            new Vector4(0f, 0f, 2f, 0.5f),
            new Vector4(0.75f, 0f, 2f, 0.5f),
        ];
        float fade = MultiFade(Vector3.zero, Vector3.forward, targets, 3);
        Assert.That(fade, Is.EqualTo(1f).Within(0.0001f), "the centered toy dominates the maximum");

        Vector4[] partial = [new Vector4(1.1f, 0f, 2f, 0.5f), new Vector4(0.75f, 0f, 2f, 0.5f)];
        float partialFade = MultiFade(Vector3.zero, Vector3.forward, partial, 2);
        Assert.That(partialFade, Is.EqualTo(0.5f).Within(0.001f), "with no centered toy the halfway band dominates");
    }

    [Test]
    public void MultiTargetFadeRespectsTargetCount()
    {
        Vector4[] targets = [new Vector4(1.1f, 0f, 2f, 0.5f), new Vector4(0f, 0f, 2f, 0.5f)];
        Assert.That(MultiFade(Vector3.zero, Vector3.forward, targets, 0), Is.EqualTo(0f), "zero targets stay invisible");
        Assert.That(MultiFade(Vector3.zero, Vector3.forward, targets, 1), Is.EqualTo(0f).Within(0.0001f), "slots beyond the count never contribute");
    }

    [Test]
    public void GpuResourcesExposeSecondaryPointerShader()
    {
        PropertyInfo? property = ResourcesType.GetProperty("SecondaryPointerShader", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        Assert.That(property, Is.Not.Null, "FerrofluidGpuResources must expose SecondaryPointerShader");
        Assert.That(property!.PropertyType.FullName, Is.EqualTo("UnityEngine.Shader"));
    }

    private static float TargetFade(Vector3 origin, Vector3 direction, Vector3 center, float outerRadius)
    {
        MethodInfo method = ControllerType.GetMethod("EvaluateSecondaryPointerTargetFade", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new AssertionException("Missing EvaluateSecondaryPointerTargetFade");
        return (float)method.Invoke(null, [origin, direction, center, outerRadius, 0.5f])!;
    }

    private static float MultiFade(Vector3 origin, Vector3 direction, Vector4[] targets, int count)
    {
        MethodInfo method = ControllerType.GetMethod("EvaluateSecondaryPointerFade", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new AssertionException("Missing EvaluateSecondaryPointerFade");
        return (float)method.Invoke(null, [origin, direction, targets, count, 0.5f])!;
    }

    private static Type GetPluginType(string typeName)
        => Assembly.Load("ChromaGLS").GetType(typeName, throwOnError: false)
            ?? throw new AssertionException($"Missing plugin type: {typeName}");
}

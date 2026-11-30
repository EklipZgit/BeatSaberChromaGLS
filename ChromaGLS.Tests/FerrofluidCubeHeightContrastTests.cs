using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace ChromaGLS.Tests;

[TestFixture]
internal sealed class FerrofluidCubeHeightContrastTests
{
    private static readonly Assembly Plugin = Assembly.Load("ChromaGLS");
    private static readonly Type Deformation = Plugin.GetType("ChromaGLS.Settings.FerrofluidPrimitiveDeformation", true)!;
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    [TestCase(1250f)]
    [TestCase(5000f)]
    public void DoublingCubeOutwardLoadProducesVisibleTotalLengthContrast(float load)
    {
        object cube = Settings(1);
        float near = Target(cube, load);
        float far = Target(cube, load * 2f);
        Assert.That(far / near, Is.InRange(1.20f, 1.40f),
            "Compare total length, not only extension above the resting spike height.");
    }

    [TestCase(1)]
    [TestCase(2)]
    public void ModerateExtensionRetainsItsForceAnchor(int shape)
    {
        object settings = Settings(shape);
        float heightUnit = (float)settings.GetType().GetField("FluidHeightScale", Instance)!.GetValue(settings)! * 0.38f;
        float strength = (float)settings.GetType().GetField("SpringStrength", Instance)!.GetValue(settings)!;
        float load = 2f * heightUnit * strength * 60f;
        Assert.That(Target(settings, load), Is.EqualTo(0.94f).Within(0.00001f));
        Assert.That(Target(settings, 0f), Is.EqualTo(0.44f).Within(0.000001f));
    }

    [TestCase(0f)]
    [TestCase(0.01f)]
    public void CompressedCubeRecoveryKeepsTheExistingViscosity(float load)
    {
        object cube = Settings(1);
        object sphere = Settings(2);
        Vector4 cubeState = new(0.03f, 0f, -0.41f, 0f);
        Vector4 sphereState = cubeState;
        for (int index = 0; index < 12; index++)
        {
            cubeState = Step(cube, cubeState, load);
            sphereState = Step(sphere, sphereState, load);
            for (int channel = 0; channel < 4; channel++)
                Assert.That(cubeState[channel], Is.EqualTo(sphereState[channel]).Within(0.000001f));
        }
        Assert.That(cubeState.x, Is.InRange(0.03f, 0.22f));
        Assert.That(Target(cube, -1000f), Is.EqualTo(Target(sphere, -1000f)).Within(0.000001f));
        Vector4 impact = Step(cube, new Vector4(0.44f, 0f, 0f, 0f), -2000f);
        Assert.That(impact.x, Is.InRange(0.029999f, 0.15f));
    }

    private static object Settings(int shape)
    {
        object config = Activator.CreateInstance(Plugin.GetType("ChromaGLS.Settings.Config", true)!, true)!;
        object mode = Enum.ToObject(Plugin.GetType("ChromaGLS.Settings.FerrofluidSurfaceShape", true)!, shape);
        return Deformation.GetMethod("EvaluateSettings", Static)!.Invoke(null, [mode, config, 0.55f / 0.9f])!;
    }

    private static float Target(object settings, float load)
        => (float)Deformation.GetMethod("EvaluateInertialHeightTarget", Static)!.Invoke(null, [settings, 0.44f, load])!;

    private static Vector4 Step(object settings, Vector4 state, float load)
        => (Vector4)Deformation.GetMethod("StepPrimitiveSpring", Static)!.Invoke(null, [settings, state, 0.44f, load, 1000f / 120f])!;
}

using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace ChromaGLS.Tests;

[TestFixture]
internal sealed class FerrofluidPhysicsWorldTests
{
    [Test]
    public void CubePhysicsSubstepsBoundTwentyDegreesPerStep()
    {
        MethodInfo substeps = GetPhysicsMethod("EvaluateCubePhysicsSubsteps");
        float rps10 = 10f * 2f * Mathf.PI;
        float rps20 = 20f * 2f * Mathf.PI;
        float dt50 = 1f / 50f;
        float dt90 = 1f / 90f;

        Assert.That(Substeps(substeps, 0f, dt50), Is.EqualTo(1), "an idle cube needs no substeps");
        Assert.That(Substeps(substeps, 0f, dt90), Is.EqualTo(1));
        Assert.That(Substeps(substeps, 2f * Mathf.PI, dt50), Is.EqualTo(1), "1 RPS stays under the bound");
        Assert.That(Substeps(substeps, 2f * Mathf.PI, dt90), Is.EqualTo(1));
        Assert.That(Substeps(substeps, rps10, dt50), Is.EqualTo(4), "10 RPS at 50 Hz is 4 substeps");
        Assert.That(Substeps(substeps, rps10, dt90), Is.EqualTo(2), "10 RPS at 90 Hz is 2 substeps");
        Assert.That(Substeps(substeps, rps20, dt50), Is.EqualTo(8), "20 RPS at 50 Hz is 8 substeps");
        Assert.That(Substeps(substeps, rps20, dt90), Is.EqualTo(4), "20 RPS at 90 Hz is 4 substeps");
    }

    private static int Substeps(MethodInfo method, float angularSpeed, float deltaTime)
        => (int)method.Invoke(null, [angularSpeed, deltaTime])!;

    private static MethodInfo GetPhysicsMethod(string name)
    {
        return GetPluginType("ChromaGLS.Settings.FerrofluidGrabPhysics")
            .GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new AssertionException($"Missing physics method: {name}");
    }

    private static Type GetPluginType(string typeName)
    {
        return Assembly.Load("ChromaGLS").GetType(typeName, throwOnError: false)
            ?? throw new AssertionException($"Missing plugin type: {typeName}");
    }
}

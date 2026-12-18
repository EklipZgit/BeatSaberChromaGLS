using System;
using System.Reflection;
using System.Runtime.Serialization;
using NUnit.Framework;
using UnityEngine;

namespace ChromaGLS.Tests;

[TestFixture]
internal sealed class FerrofluidDepthTests
{
    [Test]
    public void GrabDepthDeltaMatchesRampIntegral()
    {
        MethodInfo delta = GetPhysicsMethod("EvaluateGrabDepthDelta");
        Assert.That(delta, Is.Not.Null, "Depth movement needs an exact per-step integral of the ramped arm's-length speed.");

        float first = (float)delta!.Invoke(null, [1f, 1f, 0f, 0.02f])!;
        Assert.That(first, Is.EqualTo(0.00177f).Within(0.000001f), "The first 0.02s step must move 0.00177m.");

        float crossing = (float)delta.Invoke(null, [1f, 1f, 0.49f, 0.02f])!;
        Assert.That(crossing, Is.EqualTo(0.0149325f).Within(0.000001f), "A step crossing the 0.5s ramp end must integrate both pieces exactly.");

        float partial = (float)delta.Invoke(null, [1f, 0.25f, 0.49f, 0.02f])!;
        Assert.That(partial, Is.EqualTo(0.003733125f).Within(0.000001f), "Partial input must scale the ramped displacement.");

        float steady = (float)delta.Invoke(null, [1f, 1f, 0.6f, 0.02f])!;
        Assert.That(steady, Is.EqualTo(0.015f).Within(0.000001f), "After 0.5s the speed is constant 0.75m/s.");

        foreach (float depth in new[] { 0f, 0.25f, 1f, 2f })
        {
            float displacement = (float)delta.Invoke(null, [depth, 1f, 0f, 0.02f])!;
            Assert.That(displacement, Is.EqualTo(first), $"depth {depth} must not scale the constant-speed displacement");
        }

        float closer = (float)delta.Invoke(null, [1f, -1f, 0f, 0.02f])!;
        Assert.That(closer, Is.EqualTo(-first).Within(0.0000001f), "The closer direction mirrors the away displacement.");

        Assert.That((float)delta.Invoke(null, [1f, 0f, 0f, 0.02f])!, Is.EqualTo(0f), "Neutral input must not move.");
        Assert.That((float)delta.Invoke(null, [1f, 0f, 0.6f, 0.02f])!, Is.EqualTo(0f));
    }

    [Test]
    public void GrabDepthInwardCannotCrossBehindPointer()
    {
        MethodInfo delta = GetPhysicsMethod("EvaluateGrabDepthDelta");
        Assert.That(delta, Is.Not.Null);

        float clamped = (float)delta!.Invoke(null, [0.01f, -1f, 0f, 2f])!;
        Assert.That(clamped, Is.EqualTo(-0.01f).Within(0.000001f), "Inward movement must stop at the pointer instead of crossing behind the hand.");

        float exact = (float)delta.Invoke(null, [0.4f, -1f, 0.6f, 0.4f])!;
        Assert.That(exact, Is.EqualTo(-0.3f).Within(0.000001f));
    }

    [Test]
    public void SetGrabDepthInputClampsAndResetsRampOnDirectionChange()
    {
        Type grabbable = GetPluginType("ChromaGLS.Settings.FerrofluidGrabbable");
        MethodInfo setDepth = grabbable.GetMethod("SetGrabDepthInput", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(setDepth, Is.Not.Null, "Each held body needs its depth-stick sample stored per render.");

        BindingFlags inst = BindingFlags.Instance | BindingFlags.NonPublic;
        object body = FormatterServices.GetUninitializedObject(grabbable);
        setDepth!.Invoke(body, [1f]);
        grabbable.GetField("_grabDepthHeldTime", inst)!.SetValue(body, 0.4f);
        Assert.That((float)grabbable.GetField("_grabDepthInput", inst)!.GetValue(body)!, Is.EqualTo(1f));

        setDepth.Invoke(body, [0f]);
        Assert.That((float)grabbable.GetField("_grabDepthHeldTime", inst)!.GetValue(body)!, Is.EqualTo(0f), "Neutral must reset the ramp.");

        setDepth.Invoke(body, [1f]);
        grabbable.GetField("_grabDepthHeldTime", inst)!.SetValue(body, 0.4f);
        setDepth.Invoke(body, [-1f]);
        Assert.That((float)grabbable.GetField("_grabDepthHeldTime", inst)!.GetValue(body)!, Is.EqualTo(0f), "A reversal must reset the ramp.");
        Assert.That((float)grabbable.GetField("_grabDepthInput", inst)!.GetValue(body)!, Is.EqualTo(-1f));

        setDepth.Invoke(body, [-7f]);
        Assert.That((float)grabbable.GetField("_grabDepthInput", inst)!.GetValue(body)!, Is.EqualTo(-1f), "Input must clamp to [-1, 1].");
        setDepth.Invoke(body, [9f]);
        Assert.That((float)grabbable.GetField("_grabDepthInput", inst)!.GetValue(body)!, Is.EqualTo(1f));

        grabbable.GetField("_grabDepthHeldTime", inst)!.SetValue(body, 0.4f);
        setDepth.Invoke(body, [0.25f]);
        Assert.That((float)grabbable.GetField("_grabDepthInput", inst)!.GetValue(body)!, Is.EqualTo(0.25f));
        Assert.That((float)grabbable.GetField("_grabDepthHeldTime", inst)!.GetValue(body)!, Is.EqualTo(0.4f), "Changing magnitude without reversing must keep the ramp running.");
    }

    [Test]
    public void ReleaseAndAcquireClearDepthInput()
    {
        Type grabbable = GetPluginType("ChromaGLS.Settings.FerrofluidGrabbable");
        MethodInfo setDepth = grabbable.GetMethod("SetGrabDepthInput", BindingFlags.Instance | BindingFlags.NonPublic)!;
        MethodInfo release = grabbable.GetMethod("Release", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(release, Is.Not.Null, "Release must drop the depth sample before its unheld return.");

        BindingFlags inst = BindingFlags.Instance | BindingFlags.NonPublic;
        object body = FormatterServices.GetUninitializedObject(grabbable);
        setDepth.Invoke(body, [1f]);
        grabbable.GetField("_grabDepthHeldTime", inst)!.SetValue(body, 0.4f);
        release!.Invoke(body, null);
        Assert.That((float)grabbable.GetField("_grabDepthInput", inst)!.GetValue(body)!, Is.EqualTo(0f), "An unheld release must clear the depth direction.");
        Assert.That((float)grabbable.GetField("_grabDepthHeldTime", inst)!.GetValue(body)!, Is.EqualTo(0f), "An unheld release must clear the ramp clock.");
    }

    [Test]
    public void SetGrabDepthInputKeepsHeldBodiesIndependent()
    {
        Type grabbable = GetPluginType("ChromaGLS.Settings.FerrofluidGrabbable");
        MethodInfo setDepth = grabbable.GetMethod("SetGrabDepthInput", BindingFlags.Instance | BindingFlags.NonPublic)!;
        BindingFlags inst = BindingFlags.Instance | BindingFlags.NonPublic;
        object first = FormatterServices.GetUninitializedObject(grabbable);
        object second = FormatterServices.GetUninitializedObject(grabbable);

        setDepth.Invoke(first, [1f]);
        setDepth.Invoke(second, [-1f]);
        grabbable.GetField("_grabDepthHeldTime", inst)!.SetValue(first, 0.2f);
        grabbable.GetField("_grabDepthHeldTime", inst)!.SetValue(second, 0.7f);

        setDepth.Invoke(first, [0f]);
        Assert.That((float)grabbable.GetField("_grabDepthInput", inst)!.GetValue(second)!, Is.EqualTo(-1f));
        Assert.That((float)grabbable.GetField("_grabDepthHeldTime", inst)!.GetValue(second)!, Is.EqualTo(0.7f), "Neutral input on one body must not reset the other's ramp.");

        setDepth.Invoke(first, [-1f]);
        Assert.That((float)grabbable.GetField("_grabDepthInput", inst)!.GetValue(second)!, Is.EqualTo(-1f));
        Assert.That((float)grabbable.GetField("_grabDepthHeldTime", inst)!.GetValue(second)!, Is.EqualTo(0.7f), "A reversal on one body must not reset the other's ramp.");
    }

    [Test]
    public void SecondaryGrabDepthInputStaysIndependentOfPrimaryOnOneBody()
    {
        Type grabbable = GetPluginType("ChromaGLS.Settings.FerrofluidGrabbable");
        MethodInfo setDepth = grabbable.GetMethod("SetGrabDepthInput", BindingFlags.Instance | BindingFlags.NonPublic)!;
        MethodInfo setSecondary = grabbable.GetMethod("SetSecondaryGrabDepthInput", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(setSecondary, Is.Not.Null, "A shared body's second grip needs its own depth-stick sample.");

        BindingFlags inst = BindingFlags.Instance | BindingFlags.NonPublic;
        object body = FormatterServices.GetUninitializedObject(grabbable);

        setDepth.Invoke(body, [1f]);
        setSecondary!.Invoke(body, [-1f]);
        grabbable.GetField("_grabDepthHeldTime", inst)!.SetValue(body, 0.3f);
        grabbable.GetField("_secondaryDepthHeldTime", inst)!.SetValue(body, 0.6f);

        // Changing the primary hand's depth never disturbs the second grip's bookkeeping.
        setDepth.Invoke(body, [0f]);
        Assert.That((float)grabbable.GetField("_secondaryDepthInput", inst)!.GetValue(body)!, Is.EqualTo(-1f));
        Assert.That((float)grabbable.GetField("_secondaryDepthHeldTime", inst)!.GetValue(body)!, Is.EqualTo(0.6f));
        Assert.That((float)grabbable.GetField("_grabDepthHeldTime", inst)!.GetValue(body)!, Is.EqualTo(0f));

        // The second grip's own ramp and clamp behave exactly like the primary's.
        setSecondary.Invoke(body, [-7f]);
        Assert.That((float)grabbable.GetField("_secondaryDepthInput", inst)!.GetValue(body)!, Is.EqualTo(-1f), "Secondary input must clamp to [-1, 1].");
        Assert.That((float)grabbable.GetField("_secondaryDepthHeldTime", inst)!.GetValue(body)!, Is.EqualTo(0.6f), "A same-direction repeat keeps the secondary ramp running.");
        setSecondary.Invoke(body, [-0.25f]);
        Assert.That((float)grabbable.GetField("_secondaryDepthInput", inst)!.GetValue(body)!, Is.EqualTo(-0.25f));
        Assert.That((float)grabbable.GetField("_secondaryDepthHeldTime", inst)!.GetValue(body)!, Is.EqualTo(0.6f));
        setSecondary.Invoke(body, [1f]);
        Assert.That((float)grabbable.GetField("_secondaryDepthHeldTime", inst)!.GetValue(body)!, Is.EqualTo(0f), "A secondary reversal resets its own ramp only.");
        Assert.That((float)grabbable.GetField("_grabDepthInput", inst)!.GetValue(body)!, Is.EqualTo(0f), "Secondary input must not leak into the primary grip.");
    }

    [TestCase(0f, 0f)]
    [TestCase(0.05f, 0f)]
    [TestCase(-0.05f, 0f)]
    [TestCase(0.145f, 0.01f)]
    [TestCase(-0.145f, -0.01f)]
    [TestCase(0.525f, 0.25f)]
    [TestCase(-0.525f, -0.25f)]
    [TestCase(1f, 1f)]
    [TestCase(-1f, -1f)]
    public void DepthStickInputAppliesVerticalDeadzoneAndQuadraticResponse(float rawAxis, float expectedInput)
    {
        MethodInfo depth = GetPhysicsMethod("EvaluateGrabDepthStickInput");
        float input = (float)depth.Invoke(null, [rawAxis])!;
        Assert.That(input, Is.EqualTo(expectedInput).Within(0.000001f));
    }

    [Test]
    public void DepthStickSamplingExistsOnInputOwner()
    {
        Type magnet = GetPluginType("ChromaGLS.Settings.FerrofluidMagnetController");
        MethodInfo sample = magnet.GetMethod("SampleGrabDepthInput", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(sample, Is.Not.Null, "The input owner must expose depth-stick sampling for the holding controller.");
        Assert.That(sample!.GetParameters().Length, Is.EqualTo(1));
        Assert.That(sample.ReturnType, Is.EqualTo(typeof(float)));
    }

    private static MethodInfo GetPhysicsMethod(string name)
    {
        return GetPluginType("ChromaGLS.Settings.FerrofluidGrabPhysics")
            .GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new AssertionException($"Missing depth method: {name}");
    }

    private static Type GetPluginType(string typeName)
    {
        return Assembly.Load("ChromaGLS").GetType(typeName, throwOnError: false)
            ?? throw new AssertionException($"Missing plugin type: {typeName}");
    }
}

using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace ChromaGLS.Tests;

[TestFixture]
internal sealed class FerrofluidGrabTargetHistoryTests
{
    [Test]
    public void RingWrapDropsOldestAndKeepsInterpolating()
    {
        object history = CreateHistory();
        for (int i = 0; i <= 17; i++)
        {
            Record(history, new Vector3(i - 1, 0f, 0f), new Vector3(i, 0f, 0f), i * 0.02f, 0.02f);
        }

        // The seed and eighteen records overflow the ring, dropping samples 0 and 1.
        Assert.That(Sample(history, 0.01f), Is.EqualTo(new Vector3(2f, 0f, 0f)), "queries before the retained range must clamp to the oldest retained sample, not the dropped first point");
        Assert.That(Vector3.Distance(Sample(history, 0.15f), new Vector3(7.5f, 0f, 0f)), Is.LessThan(0.000001f), "wrapped rings still interpolate between retained stamps");
        Assert.That(Vector3.Distance(Sample(history, 0.35f), new Vector3(17.5f, 0f, 0f)), Is.LessThan(0.000002f));
    }

    [Test]
    public void AverageWeightsUnevenSamplesByTimeAndClipsTheOldestInterval()
    {
        object history = CreateHistory();
        MethodInfo average = HistoryType.GetMethod("RecordAverage", BindingFlags.Instance | BindingFlags.NonPublic)!;
        average.Invoke(history, [Vector3.zero, Vector3.zero, 0f, 0f]);
        average.Invoke(history, [Vector3.zero, 4f * Vector3.right, 0.016f, 0.016f]);
        Vector3 previous = (Vector3)average.Invoke(history, [Vector3.zero, Vector3.right, 0.024f, 0.008f])!;
        Vector3 latest = (Vector3)average.Invoke(history, [Vector3.zero, 3f * Vector3.right, 0.040f, 0.016f])!;

        Assert.That(latest.x, Is.EqualTo(2.375f).Within(0.000001f));
        Assert.That(Sample(history, 0.032f).x, Is.EqualTo((latest.x + previous.x) * 0.5f).Within(0.000001f));

        Translate(history, Vector3.up);
        Vector3 translated = (Vector3)average.Invoke(history, [Vector3.up, (3f * Vector3.right) + Vector3.up, 0.040f, 0.016f])!;
        Assert.That(Vector3.Distance(translated, latest + Vector3.up), Is.LessThan(0.000001f));
    }

    [Test]
    public void RepeatedStampReplacesLatestWithoutZeroTimeInterval()
    {
        object history = CreateHistory();
        Record(history, Vector3.zero, Vector3.right, 1f, 0.02f);
        Record(history, Vector3.right, new Vector3(3f, 0f, 0f), 1f, 0.02f);

        Assert.That(Sample(history, 1f), Is.EqualTo(new Vector3(3f, 0f, 0f)), "a repeated stamp replaces the newest recorded position");
        Vector3 mid = Sample(history, 0.99f);
        Assert.That(!float.IsNaN(mid.x) && !float.IsNaN(mid.y) && !float.IsNaN(mid.z) && !float.IsInfinity(mid.x) && !float.IsInfinity(mid.y) && !float.IsInfinity(mid.z), Is.True, "replacing the stamp must not create a zero-time interval");
        Assert.That(mid.x, Is.InRange(0f, 3f));
    }

    [Test]
    public void NonPositiveSampleDtAndZeroStepStayFinite()
    {
        object history = CreateHistory();
        Record(history, Vector3.zero, Vector3.one, 2f, 0f);
        Assert.That(Sample(history, 99f), Is.EqualTo(Vector3.one), "a zero-interval record cannot forecast");
        Assert.That(Sample(history, 1f), Is.EqualTo(Vector3.zero));

        object still = CreateHistory();
        Record(still, Vector3.one, Vector3.one, 2f, -0.02f);
        Vector3 value = Sample(still, 99f);
        Assert.That(!float.IsNaN(value.x) && !float.IsNaN(value.y) && !float.IsNaN(value.z) && !float.IsInfinity(value.x) && !float.IsInfinity(value.y) && !float.IsInfinity(value.z), Is.True);
        Assert.That(value, Is.EqualTo(Vector3.one), "a stopped target returns its position verbatim");
    }

    [Test]
    public void ConstantVelocityMotionTracksExactlyAtRenderMicroTimes()
    {
        object history = CreateHistory();
        Vector3 origin = new(0.3f, -0.2f, 0.5f);
        Vector3 velocity = new(3f, -1.5f, 0.75f);
        Vector3 previous = origin;
        for (int i = 0; i < 6; i++)
        {
            float stamp = 1f + (i * 0.02f);
            Vector3 filtered = origin + (velocity * (stamp - 1f));
            Record(history, previous, filtered, stamp, 0.02f);
            previous = filtered;
        }

        // Physics-cadence queries landing at arbitrary render micro-times ride the measured
        // straight-line motion exactly, with no stall or step between hand samples.
        foreach (float t in new[] { 1.007f, 1.021f, 1.033f, 1.055f, 1.077f, 1.091f, 1.104f })
        {
            Vector3 actual = Sample(history, t);
            Vector3 expected = origin + (velocity * (t - 1f));
            Assert.That(Vector3.Distance(actual, expected), Is.LessThan(0.000001f), $"micro-time query at {t} must follow the recorded trajectory");
        }

        // A query one half input frame ahead of the newest record follows the same velocity.
        float latestStamp = 1f + (5 * 0.02f);
        Vector3 ahead = Sample(history, latestStamp + 0.01f);
        Assert.That(Vector3.Distance(ahead, origin + (velocity * (latestStamp + 0.01f - 1f))), Is.LessThan(0.000001f));
    }

    [Test]
    public void ForecastCapsAtOneInputFramePastTheLatestSample()
    {
        object history = CreateHistory();
        Record(history, Vector3.zero, Vector3.zero, 1f, 0.02f);
        Record(history, Vector3.zero, new Vector3(0.2f, -0.1f, 0.05f), 1.02f, 0.02f);
        Vector3 step = new(0.2f, -0.1f, 0.05f);

        Assert.That(Vector3.Distance(Sample(history, 1.03f), step + (step * 0.5f)), Is.LessThan(0.000001f));
        Vector3 cap = step + step;
        Assert.That(Sample(history, 1.04f), Is.EqualTo(cap));
        Assert.That(Sample(history, 50f), Is.EqualTo(cap), "far-future queries still stop at the one-frame forecast cap");
    }

    [Test]
    public void TranslateShiftsEveryStoredSampleTogether()
    {
        object history = CreateHistory();
        Record(history, Vector3.zero, Vector3.right, 1f, 0.02f);
        Record(history, Vector3.right, new Vector3(2f, 0f, 0f), 1.02f, 0.02f);
        Vector3 shift = new(0f, 0.5f, -0.25f);
        Translate(history, shift);

        Assert.That(Sample(history, 0.5f), Is.EqualTo(Vector3.zero + shift));
        Assert.That(Vector3.Distance(Sample(history, 1.01f), new Vector3(1.5f, 0f, 0f) + shift), Is.LessThan(0.000001f));
        Assert.That(Vector3.Distance(Sample(history, 1.03f), new Vector3(2.5f, 0f, 0f) + shift), Is.LessThan(0.000001f), "the forecast moves with the same depth shift");
    }

    [Test]
    public void ClearDropsAllSamplesAndAllowsCleanRerecord()
    {
        object history = CreateHistory();
        Record(history, Vector3.zero, Vector3.one, 1f, 0.02f);
        Clear(history);
        Vector3 fallback = new(9f, 9f, 9f);
        Assert.That(Sample(history, 1f, fallback), Is.EqualTo(fallback), "an emptied history returns the caller fallback");

        Record(history, new Vector3(4f, 0f, 0f), new Vector3(5f, 0f, 0f), 3f, 0.02f);
        Assert.That(Vector3.Distance(Sample(history, 2.99f), new Vector3(4.5f, 0f, 0f)), Is.LessThan(0.000001f), "re-recording after clear reseeds cleanly with no stale state");
    }

    private static Type HistoryType => PluginAssembly.GetType("ChromaGLS.Settings.FerrofluidGrabTargetHistory", true)!;

    private static Assembly PluginAssembly => Assembly.Load("ChromaGLS");

    private static object CreateHistory()
    {
        return Activator.CreateInstance(HistoryType, true)!;
    }

    private static void Record(object history, Vector3 previous, Vector3 filtered, float stamp, float sampleDt)
    {
        HistoryType.GetMethod("Record", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(history, [previous, filtered, stamp, sampleDt]);
    }

    private static Vector3 Sample(object history, float requestedTime)
    {
        return Sample(history, requestedTime, Vector3.negativeInfinity);
    }

    private static Vector3 Sample(object history, float requestedTime, Vector3 fallback)
    {
        return (Vector3)HistoryType.GetMethod("Sample", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(history, [requestedTime, fallback])!;
    }

    private static void Translate(object history, Vector3 delta)
    {
        HistoryType.GetMethod("Translate", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(history, [delta]);
    }

    private static void Clear(object history)
    {
        HistoryType.GetMethod("Clear", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(history, null);
    }
}

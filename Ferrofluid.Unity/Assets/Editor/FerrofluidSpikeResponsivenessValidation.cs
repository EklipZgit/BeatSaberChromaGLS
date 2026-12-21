using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEngine;

namespace ChromaGLS.FerrofluidBundle
{
    // The impulse-response dials must change only their owned components of a real physics kick
    // while the authored defaults determine the baseline response.
    internal static class FerrofluidSpikeResponsivenessValidation
    {
        private const float DeltaTimeSeconds = 1f / 120f;

        public static void Run() => FerrofluidValidationRunner.Run(typeof(FerrofluidSpikeResponsivenessValidation));

        private static void RunRuntime()
        {
            var failures = new List<string>();
            foreach (string shape in new[] { "RoundedCube", "Sphere" })
            {
                RunComparison(failures, shape, "inward", Vector3.down * 4f,
                    Array.Empty<(string Name, float Value)>(),
                    new[] { ("FerrofluidSpikeImpulseInwardGain", 2f) },
                    (baseline, tuned) =>
                    {
                        Require(tuned.EarlyMinimumTopHeight < baseline.EarlyMinimumTopHeight - 0.015f,
                            $"inward gain deepened the top sink by only {baseline.EarlyMinimumTopHeight - tuned.EarlyMinimumTopHeight:F6}");
                        Require(Mathf.Abs(tuned.MaximumBottomHeight - baseline.MaximumBottomHeight) < 0.01f,
                            $"inward gain changed the outward bottom response by {tuned.MaximumBottomHeight - baseline.MaximumBottomHeight:F6}");
                    });

                RunComparison(failures, shape, "outward", Vector3.down * 10f,
                    Array.Empty<(string Name, float Value)>(),
                    new[]
                    {
                        ("FerrofluidSpikeImpulseOutwardGain", 2f),
                        ("FerrofluidSpikeStretchCompression", 0f),
                    },
                    (baseline, tuned) =>
                    {
                        Require(tuned.MaximumBottomHeight > 1.37f,
                            $"tuned outward response peak {tuned.MaximumBottomHeight:F6} did not pass the height knee");
                        Require(tuned.MaximumBottomHeight > baseline.MaximumBottomHeight + 0.03f,
                            $"outward gain/compression extended the bottom response by only {tuned.MaximumBottomHeight - baseline.MaximumBottomHeight:F6}");
                    });

                RunComparison(failures, shape, "lateral", Vector3.right * 4f,
                    Array.Empty<(string Name, float Value)>(),
                    new[] { ("FerrofluidSpikeImpulseLateralGain", 2f) },
                    (baseline, tuned) =>
                    {
                        Require(tuned.MaximumTopLateral > baseline.MaximumTopLateral + 0.008f,
                            $"lateral gain increased top sideways displacement by only {tuned.MaximumTopLateral - baseline.MaximumTopLateral:F6}");
                    });

                RunComparison(failures, shape, "spring", Vector3.down * 4f,
                    Array.Empty<(string Name, float Value)>(),
                    new[]
                    {
                        ("FerrofluidSpikeSpringStrength", 100f),
                        ("FerrofluidSpikeSpringDamping", 4f),
                    },
                    (baseline, tuned) =>
                    {
                        Require(tuned.EarlyMinimumTopHeight < baseline.EarlyMinimumTopHeight - 0.008f,
                            $"weakening the spring changed inward sink by only {baseline.EarlyMinimumTopHeight - tuned.EarlyMinimumTopHeight:F6}");
                        Require(tuned.MaximumBottomHeight > baseline.MaximumBottomHeight + 0.008f,
                            $"weakening the spring changed outward rebound by only {tuned.MaximumBottomHeight - baseline.MaximumBottomHeight:F6}");
                    });
            }

            if (failures.Count != 0)
                throw new Exception($"{failures.Count} spike responsiveness cases failed: {string.Join(" | ", failures)}");

            Debug.Log("[FerrofluidSpikeResponsivenessValidation] PASS: impulse response, compression, and spring dials measurably steer real GPU spike impulses.");
        }

        private static void RunComparison(
            List<string> failures,
            string shape,
            string label,
            Vector3 impulse,
            (string Name, float Value)[] baselineSettings,
            (string Name, float Value)[] tunedSettings,
            Action<Measurements, Measurements> validate)
        {
            try
            {
                Measurements baseline = Measure(shape, impulse, baselineSettings);
                Measurements tuned = Measure(shape, impulse, tunedSettings);
                Debug.Log(string.Format(
                    CultureInfo.InvariantCulture,
                    "[FerrofluidSpikeResponsivenessValidation][SUMMARY] {0}-{1} baseTopMin={2:F6} tunedTopMin={3:F6} baseBottomMax={4:F6} tunedBottomMax={5:F6} baseTopLateral={6:F6} tunedTopLateral={7:F6} baseEarlyTopMin={8:F6} tunedEarlyTopMin={9:F6}",
                    shape,
                    label,
                    baseline.MinimumTopHeight,
                    tuned.MinimumTopHeight,
                    baseline.MaximumBottomHeight,
                    tuned.MaximumBottomHeight,
                    baseline.MaximumTopLateral,
                    tuned.MaximumTopLateral,
                    baseline.EarlyMinimumTopHeight,
                    tuned.EarlyMinimumTopHeight));
                validate(baseline, tuned);
            }
            catch (Exception exception)
            {
                Exception failure = exception.GetBaseException();
                failures.Add($"{shape}-{label}: {failure.Message}");
                Debug.LogException(exception);
            }
        }

        private static Measurements Measure(string shape, Vector3 impulse, (string Name, float Value)[] settings)
        {
            object config = FerrofluidValidationRuntime.CreateConfig();
            config.GetType().GetProperty("SimulationSteps")!.SetValue(config, 1);
            // Tall enough spikes keep the fixed impulse below the geometric clamp so the dial comparison measures spring response rather than the clip.
            FerrofluidValidationRuntime.SetConfig(config, "FerrofluidSpikeHeightScale", 2f);
            foreach ((string name, float value) in settings)
                FerrofluidValidationRuntime.SetConfig(config, name, value);

            using FerrofluidValidationRuntime runtime = new(shape, config);
            var renderer = (MeshRenderer)runtime.Get("_renderer");
            renderer.transform.localScale = Vector3.one * 0.55f;
            Type environment = config.GetType().Assembly.GetType("ChromaGLS.Settings.FerrofluidEnvironmentObjects", true)!;
            float sourceScale = (float)environment.GetMethod("EvaluateSourceWorldScale", BindingFlags.Static | BindingFlags.NonPublic)!
                .Invoke(null, new object[] { renderer.transform })!;
            runtime.Invoke("ApplyWorldScaleParameters", sourceScale);

            Step(runtime);
            Vector3[] homes = runtime.ReadHomes();
            int top = 0;
            int bottom = 0;
            for (int index = 1; index < runtime.Count; index++)
            {
                if (homes[index].y > homes[top].y)
                    top = index;
                if (homes[index].y < homes[bottom].y)
                    bottom = index;
            }

            Type shapeType = config.GetType().Assembly.GetType("ChromaGLS.Settings.FerrofluidSurfaceShape", true)!;
            object shapeValue = Enum.Parse(shapeType, shape);
            object[] roundnessArguments = { shapeValue, config };
            float roundness = (float)environment.GetMethod("EvaluateRoundness", BindingFlags.Static | BindingFlags.NonPublic)!
                .Invoke(null, roundnessArguments)!;
            Vector3 topNormal = (Vector3)environment.GetMethod("EvaluateSurfaceNormalFromDirection", BindingFlags.Static | BindingFlags.NonPublic)!
                .Invoke(null, new object[] { shapeValue, homes[top].normalized, roundness })!;

            for (int frame = 0; frame < 119; frame++)
                Step(runtime);

            runtime.Invoke("RecordPrimitivePhysicsImpulse", impulse, Vector3.zero);
            float minimumTopHeight = float.MaxValue;
            float earlyMinimumTopHeight = float.MaxValue;
            float maximumBottomHeight = 0f;
            float maximumTopLateral = 0f;
            for (int frame = 0; frame < 45; frame++)
            {
                Step(runtime);
                Color[] spring = FerrofluidValidationRuntime.Read((Texture)runtime.Get("_springCurrent"));
                minimumTopHeight = Mathf.Min(minimumTopHeight, spring[top].r);
                if (frame < 3)
                    earlyMinimumTopHeight = Mathf.Min(earlyMinimumTopHeight, spring[top].r);
                maximumBottomHeight = Mathf.Max(maximumBottomHeight, spring[bottom].r);
                Vector3 offset = new(spring[top].g, spring[top].b, spring[top].a);
                Vector3 lateral = offset - (topNormal * Vector3.Dot(topNormal, offset));
                maximumTopLateral = Mathf.Max(maximumTopLateral, lateral.magnitude);
            }

            return new Measurements(minimumTopHeight, maximumBottomHeight, maximumTopLateral, earlyMinimumTopHeight);
        }

        private static void Step(FerrofluidValidationRuntime runtime)
        {
            runtime.Invoke("SetPrimitiveFluidGravity", 0f);
            runtime.Invoke("SetPrimitiveMotion", Vector3.zero, Vector3.zero);
            runtime.Invoke("RecordPrimitivePhysicsImpulse", Vector3.zero, Vector3.zero);
            runtime.Invoke("AdvancePrimitiveSimulation", DeltaTimeSeconds);
            runtime.Invoke("EnsurePresentationHeightMap");
            runtime.Invoke("RenderSurfaceNormals");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
                throw new Exception(message);
        }

        private readonly struct Measurements
        {
            internal Measurements(float minimumTopHeight, float maximumBottomHeight, float maximumTopLateral, float earlyMinimumTopHeight)
            {
                MinimumTopHeight = minimumTopHeight;
                MaximumBottomHeight = maximumBottomHeight;
                MaximumTopLateral = maximumTopLateral;
                EarlyMinimumTopHeight = earlyMinimumTopHeight;
            }

            internal float MinimumTopHeight { get; }
            internal float MaximumBottomHeight { get; }
            internal float MaximumTopLateral { get; }
            internal float EarlyMinimumTopHeight { get; }
        }
    }
}

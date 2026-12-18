using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEngine;

namespace ChromaGLS.FerrofluidBundle
{
    // Resting support gravity is continuous: hitches and catch-up frames must not turn it into
    // visible 50 Hz impulses, while removing support must let the spikes relax back to neutral.
    internal static class FerrofluidRestingGravityStabilityValidation
    {
        private static readonly float[] JitterSeconds =
        {
            0.0063f,
            0.0112f,
            0.0187f,
            0.0063f,
            0.0334f,
            0.0081f,
            0.0688f,
            0.0144f,
            0.0063f,
            0.0249f,
        };

        public static void Run() => FerrofluidValidationRunner.Run(typeof(FerrofluidRestingGravityStabilityValidation));

        private static void RunRuntime()
        {
            var failures = new List<string>();
            foreach (string shape in new[] { "RoundedCube", "Sphere" })
            {
                foreach (int steps in new[] { 1, 2 })
                {
                    foreach (string cadence in new[] { "steady120", "steady86", "jitter" })
                    {
                        string label = $"{shape}-s{steps}-{cadence}";
                        try
                        {
                            CaseMetrics metrics = RunCase(shape, steps, cadence);
                            Debug.Log(string.Format(
                                CultureInfo.InvariantCulture,
                                "[FerrofluidRestingGravityStabilityValidation][SUMMARY] {0} topH={1:F6} bottomH={2:F6} maxDH={3:F7} topV={4:F7} svY={5:F7} normDeg={6:F6} posMm={7:F6} freeTopH={8:F6} freeNormDeg={9:F6}",
                                label,
                                metrics.TopHeight,
                                metrics.BottomHeight,
                                metrics.MaximumHeightDelta,
                                metrics.MaximumTopVelocity,
                                metrics.MaximumSiteVelocityY,
                                metrics.MaximumNormalDegrees,
                                metrics.MaximumPositionMillimeters,
                                metrics.FreeTopHeight,
                                metrics.FreeMaximumNormalDegrees));
                        }
                        catch (Exception exception)
                        {
                            Exception failure = exception.GetBaseException();
                            failures.Add($"{label}: {failure.Message}");
                            Debug.LogException(exception);
                        }
                    }
                }
            }

            if (failures.Count != 0)
                throw new Exception($"{failures.Count} resting gravity stability cases failed: {string.Join(" | ", failures)}");

            Debug.Log("[FerrofluidRestingGravityStabilityValidation] PASS: continuous support gravity preserves sag without cadence-dependent resting oscillation.");
        }

        private static CaseMetrics RunCase(string shape, int simulationSteps, string cadence)
        {
            object config = FerrofluidValidationRuntime.CreateConfig();
            config.GetType().GetProperty("SimulationSteps")!.SetValue(config, simulationSteps);
            using FerrofluidValidationRuntime runtime = new(shape, config);
            var renderer = (MeshRenderer)runtime.Get("_renderer");
            renderer.transform.localScale = Vector3.one * 0.55f;
            Type environment = config.GetType().Assembly.GetType("ChromaGLS.Settings.FerrofluidEnvironmentObjects", true)!;
            float sourceScale = (float)environment.GetMethod("EvaluateSourceWorldScale", BindingFlags.Static | BindingFlags.NonPublic)!
                .Invoke(null, new object[] { renderer.transform })!;
            runtime.Invoke("ApplyWorldScaleParameters", sourceScale);

            Type physics = config.GetType().Assembly.GetType("ChromaGLS.Settings.FerrofluidGrabPhysics", true)!;
            float gravityMagnitude = (float)physics.GetField("GravityMagnitude", BindingFlags.Static | BindingFlags.NonPublic)!.GetRawConstantValue()!;
            float steadyGravity = 0.025f * gravityMagnitude;
            Step(runtime, steadyGravity, FrameSeconds(cadence, 0));

            Material surface = (Material)runtime.Get("_surfaceMaterial");
            if (surface.GetTexture("_SurfaceNormalTex") is not RenderTexture normals
                || surface.GetTexture("_SurfacePositionTex") is not RenderTexture positions)
                throw new Exception("surface normal/position caches are not bound");

            Vector3[] homes = runtime.ReadHomes();
            int top = 0;
            int bottom = 0;
            for (int index = 1; index < homes.Length; index++)
            {
                if (homes[index].y > homes[top].y)
                    top = index;
                if (homes[index].y < homes[bottom].y)
                    bottom = index;
            }

            for (int frame = 1; frame < 200; frame++)
                Step(runtime, steadyGravity, FrameSeconds(cadence, frame));

            Color[] spring = FerrofluidValidationRuntime.Read((Texture)runtime.Get("_springCurrent"));
            float previousTop = spring[top].r;
            float previousBottom = spring[bottom].r;
            Color[] previousNormals = FerrofluidValidationRuntime.Read(normals);
            Color[] previousPositions = FerrofluidValidationRuntime.Read(positions);
            float topHeight = previousTop;
            float bottomHeight = previousBottom;
            float maximumHeightDelta = 0f;
            float maximumTopVelocity = 0f;
            float maximumSiteVelocityY = 0f;
            float maximumNormalDegrees = 0f;
            float maximumPositionMillimeters = 0f;

            for (int frame = 0; frame < 60; frame++)
            {
                float dt = FrameSeconds(cadence, frame);
                Step(runtime, steadyGravity, dt);
                spring = FerrofluidValidationRuntime.Read((Texture)runtime.Get("_springCurrent"));
                topHeight = spring[top].r;
                bottomHeight = spring[bottom].r;
                maximumHeightDelta = Mathf.Max(
                    maximumHeightDelta,
                    Mathf.Max(Mathf.Abs(topHeight - previousTop), Mathf.Abs(bottomHeight - previousBottom)));
                maximumTopVelocity = Mathf.Max(maximumTopVelocity, Mathf.Abs((topHeight - previousTop) / dt));

                Color[] siteVelocities = FerrofluidValidationRuntime.Read((Texture)runtime.Get("_siteVelocity"));
                for (int index = 0; index < siteVelocities.Length; index++)
                    maximumSiteVelocityY = Mathf.Max(maximumSiteVelocityY, Mathf.Abs(siteVelocities[index].g));

                Color[] currentNormals = FerrofluidValidationRuntime.Read(normals);
                Color[] currentPositions = FerrofluidValidationRuntime.Read(positions);
                CompareSurfaceCache(
                    surface,
                    previousNormals,
                    currentNormals,
                    previousPositions,
                    currentPositions,
                    ref maximumNormalDegrees,
                    ref maximumPositionMillimeters);
                previousNormals = currentNormals;
                previousPositions = currentPositions;
                previousTop = topHeight;
                previousBottom = bottomHeight;
            }

            Require(topHeight > 0.425f && topHeight < 0.436f, $"top pole height {topHeight:F6} lost the continuous resting sag");
            Require(bottomHeight > topHeight, $"bottom pole height {bottomHeight:F6} must exceed the sagged top height {topHeight:F6}");
            Require(maximumHeightDelta < 0.0001f, $"frame height delta {maximumHeightDelta:F7} exceeds 0.0001");
            Require(maximumTopVelocity < 0.0005f, $"top spring velocity {maximumTopVelocity:F7} exceeds 0.0005");
            Require(maximumSiteVelocityY < 0.0005f, $"site vertical velocity {maximumSiteVelocityY:F7} exceeds 0.0005");
            Require(maximumNormalDegrees < 0.05f, $"normal delta {maximumNormalDegrees:F6}deg exceeds 0.05deg");
            Require(maximumPositionMillimeters < 0.01f, $"position delta {maximumPositionMillimeters:F6}mm exceeds 0.01mm");

            float freeMaximumNormalDegrees = 0f;
            for (int frame = 0; frame < 300; frame++)
            {
                float dt = FrameSeconds(cadence, frame);
                Step(runtime, 0f, dt);
                if (frame < 239)
                    continue;

                Color[] currentNormals = FerrofluidValidationRuntime.Read(normals);
                Color[] currentPositions = FerrofluidValidationRuntime.Read(positions);
                if (frame >= 240)
                {
                    float positionMillimeters = 0f;
                    CompareSurfaceCache(
                        surface,
                        previousNormals,
                        currentNormals,
                        previousPositions,
                        currentPositions,
                        ref freeMaximumNormalDegrees,
                        ref positionMillimeters);
                }

                previousNormals = currentNormals;
                previousPositions = currentPositions;
            }

            spring = FerrofluidValidationRuntime.Read((Texture)runtime.Get("_springCurrent"));
            float freeTopHeight = spring[top].r;
            Require(Mathf.Abs(freeTopHeight - 0.44f) < 0.001f, $"freefall top height {freeTopHeight:F6} did not relax to neutral");
            Require(freeMaximumNormalDegrees < 0.05f, $"freefall normal delta {freeMaximumNormalDegrees:F6}deg exceeds 0.05deg");

            return new CaseMetrics(
                topHeight,
                bottomHeight,
                maximumHeightDelta,
                maximumTopVelocity,
                maximumSiteVelocityY,
                maximumNormalDegrees,
                maximumPositionMillimeters,
                freeTopHeight,
                freeMaximumNormalDegrees);
        }

        private static void Step(FerrofluidValidationRuntime runtime, float steadyGravity, float dt)
        {
            runtime.Invoke("SetPrimitiveFluidGravity", steadyGravity);
            runtime.Invoke("SetPrimitiveMotion", Vector3.zero, Vector3.zero);
            runtime.Invoke("RecordPrimitivePhysicsImpulse", Vector3.zero, Vector3.zero);
            runtime.Invoke("AdvancePrimitiveSimulation", dt);
            runtime.Invoke("EnsurePresentationHeightMap");
            runtime.Invoke("RenderSurfaceNormals");
        }

        private static float FrameSeconds(string cadence, int frame)
            => cadence switch
            {
                "steady120" => 1f / 120f,
                "steady86" => 0.01167f,
                _ => JitterSeconds[frame % JitterSeconds.Length],
            };

        private static void CompareSurfaceCache(
            Material surface,
            Color[] previousNormals,
            Color[] currentNormals,
            Color[] previousPositions,
            Color[] currentPositions,
            ref float maximumNormalDegrees,
            ref float maximumPositionMillimeters)
        {
            int logicalSize = Mathf.Max(1, Mathf.RoundToInt(surface.GetFloat("_SurfaceNormalLogicalSize")));
            int stride = Mathf.Max(1, logicalSize / 32);
            int width = Mathf.RoundToInt(Mathf.Sqrt(previousNormals.Length));
            for (int y = 0; y < logicalSize; y += stride)
            {
                for (int x = 0; x < logicalSize; x += stride)
                {
                    int index = ((y + 2) * width) + x + 2;
                    Vector3 beforeNormal = new(previousNormals[index].r, previousNormals[index].g, previousNormals[index].b);
                    Vector3 afterNormal = new(currentNormals[index].r, currentNormals[index].g, currentNormals[index].b);
                    if (beforeNormal.sqrMagnitude > 0.25f && afterNormal.sqrMagnitude > 0.25f)
                        maximumNormalDegrees = Mathf.Max(maximumNormalDegrees, Vector3.Angle(beforeNormal, afterNormal));

                    Vector3 beforePosition = new(previousPositions[index].r, previousPositions[index].g, previousPositions[index].b);
                    Vector3 afterPosition = new(currentPositions[index].r, currentPositions[index].g, currentPositions[index].b);
                    maximumPositionMillimeters = Mathf.Max(maximumPositionMillimeters, Vector3.Distance(beforePosition, afterPosition) * 1000f);
                }
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
                throw new Exception(message);
        }

        private sealed class CaseMetrics
        {
            internal CaseMetrics(
                float topHeight,
                float bottomHeight,
                float maximumHeightDelta,
                float maximumTopVelocity,
                float maximumSiteVelocityY,
                float maximumNormalDegrees,
                float maximumPositionMillimeters,
                float freeTopHeight,
                float freeMaximumNormalDegrees)
            {
                TopHeight = topHeight;
                BottomHeight = bottomHeight;
                MaximumHeightDelta = maximumHeightDelta;
                MaximumTopVelocity = maximumTopVelocity;
                MaximumSiteVelocityY = maximumSiteVelocityY;
                MaximumNormalDegrees = maximumNormalDegrees;
                MaximumPositionMillimeters = maximumPositionMillimeters;
                FreeTopHeight = freeTopHeight;
                FreeMaximumNormalDegrees = freeMaximumNormalDegrees;
            }

            internal float TopHeight { get; }
            internal float BottomHeight { get; }
            internal float MaximumHeightDelta { get; }
            internal float MaximumTopVelocity { get; }
            internal float MaximumSiteVelocityY { get; }
            internal float MaximumNormalDegrees { get; }
            internal float MaximumPositionMillimeters { get; }
            internal float FreeTopHeight { get; }
            internal float FreeMaximumNormalDegrees { get; }
        }
    }
}

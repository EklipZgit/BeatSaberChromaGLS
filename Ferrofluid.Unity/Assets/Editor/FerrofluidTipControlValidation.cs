using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChromaGLS.FerrofluidBundle
{
    // Measures the actual apex steepness of the rendered primitive tip through the world-position
    // probe pass on the production 448 vertex grid, using the six mesh faces incident to the peak
    // vertex. Higher tip sharpening must steepen the rendered apex, the extended aspect range must
    // add real slope without collapsing height, and a tall slender spike must auto-disable the
    // correction even at strength 4. Fixture guards throw instead of collecting failures so an
    // invalid setup can never look like a product result.
    internal static class FerrofluidTipControlValidation
    {
        private const int Grid = 448;
        private const int Half = 16;
        private const int Side = 2 * Half + 1;

        public static void Run() => FerrofluidValidationRunner.Run(typeof(FerrofluidTipControlValidation));

        private static void RunRuntime()
        {
            List<string> failures = new();
            foreach (string shapeName in new[] { "RoundedCube", "Sphere" })
                RunShape(shapeName, failures);
            if (failures.Count != 0)
                throw new InvalidOperationException(string.Join("\n", failures));
        }

        private static void RunShape(string shapeName, List<string> failures)
        {
            object config = FerrofluidValidationRuntime.CreateConfig();
            config.GetType().GetProperty("FerrofluidSpikesEnabled")!.SetValue(config, true);
            using FerrofluidValidationRuntime runtime = new(shapeName, config);
            MeshRenderer renderer = (MeshRenderer)runtime.Get("_renderer");
            renderer.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            renderer.transform.localScale = Vector3.one * 0.55f;
            Material simulation = (Material)runtime.Get("_simulationMaterial");
            Material surface = (Material)runtime.Get("_surfaceMaterial");
            Vector2 siteUv = new(0.62f, 0.57f);

            FerrofluidValidationRuntime.SetConfig(config, "FerrofluidPrimitiveTipRoundness", 0f);

            (float cap, float aspect, float spring, string label)[] cases =
            {
                (0f, 1f, 0.44f, "A"),
                (1f, 1f, 0.44f, "B"),
                (1f, 4f, 0.44f, "C"),
                (1f, 0f, 1.37f, "D"),
                (1f, 4f, 1.37f, "E"),
            };
            Dictionary<string, (float peak, float slope)> metrics = new();
            Dictionary<string, Color[]> positionsByLabel = new();
            foreach ((float cap, float aspect, float spring, string label) in cases)
            {
                FerrofluidValidationRuntime.SetConfig(config, "FerrofluidPrimitiveTipCapRounding", cap);
                FerrofluidValidationRuntime.SetConfig(config, "FerrofluidPrimitiveTipAspectCorrection", aspect);
                runtime.Apply(config);
                simulation.SetInt("_ParticleCount", 1);
                Texture stateTexture = (Texture)runtime.Get("_currentState");
                Color[] state = new Color[stateTexture.width * stateTexture.height];
                state[0] = new Color(siteUv.x * 2f - 1f, siteUv.y * 2f - 1f, 0f, 0f);
                runtime.WriteState(state);
                FillSpringState(runtime, spring);
                runtime.Invoke("RenderHeightMap", 0f);
                runtime.Set("_lastSimulationAt", Time.unscaledTime);
                runtime.Set("_simulationAccumulator", 0f);
                runtime.Invoke(
                    "UpdatePrimitiveFrame",
                    0.55f / 0.9f,
                    new Vector3(0f, 0f, -1000f),
                    Vector3.zero,
                    0f,
                    new Vector3(0f, 0f, -1000f),
                    0f,
                    Vector3.zero,
                    Vector3.zero,
                    1f);
                Color[] deformation = FerrofluidValidationRuntime.Read((Texture)runtime.Get("_siteDeformation"));
                Vector3 axis = new(deformation[0].r, deformation[0].g, deformation[0].b);
                axis.Normalize();

                Vector2Int center = new(Mathf.FloorToInt(siteUv.x * Grid), Mathf.FloorToInt(siteUv.y * Grid));
                Vector2[] queries = new Vector2[Side * Side];
                for (int y = -Half; y <= Half; y++)
                {
                    for (int x = -Half; x <= Half; x++)
                        queries[(y + Half) * Side + (x + Half)] = new Vector2(center.x + x, center.y + y) / Grid;
                }

                Color[] positions = FerrofluidSurfaceProbe.Sample(surface, queries, 0, renderer.transform.localToWorldMatrix);
                Color[] basePositions;
                surface.SetFloat("_SpikesEnabled", 0f);
                try
                {
                    basePositions = FerrofluidSurfaceProbe.Sample(surface, queries, 0, renderer.transform.localToWorldMatrix);
                }
                finally
                {
                    surface.SetFloat("_SpikesEnabled", 1f);
                }

                metrics[label] = MeasureApexSlope(shapeName + " " + label, positions, basePositions, axis);
                positionsByLabel[label] = positions;
            }

            (float peakA, float slopeA) = metrics["A"];
            (float peakB, float slopeB) = metrics["B"];
            (float peakC, float slopeC) = metrics["C"];
            if (!(slopeB >= 1.1f * slopeA))
                failures.Add($"{shapeName}: cap=1 apex slope {slopeB:R} not >= 110% of cap=0 slope {slopeA:R}; higher tip sharpening must steepen the rendered apex.");
            if (!(slopeC >= 1.2f * slopeB))
                failures.Add($"{shapeName}: correction=4 apex slope {slopeC:R} not >= 120% of correction=1 slope {slopeB:R}; the extended range must add visible steepness.");
            if (!(peakC >= 0.8f * peakB))
                failures.Add($"{shapeName}: correction=4 peak {peakC:R} collapsed below 80% of correction=1 peak {peakB:R}.");
            float maxPositionDiff = MaxPositionDifference(positionsByLabel["D"], positionsByLabel["E"]);
            if (!(maxPositionDiff <= 0.00001f))
                failures.Add($"{shapeName}: correction=4 changed a tall slender spike by {maxPositionDiff:R}m; spring 1.37 must keep positions within 1e-5.");

            FerrofluidValidationRuntime.SetConfig(config, "FerrofluidPrimitiveTipRoundness", -1f);
            runtime.Apply(config);
            float boundRoundness = simulation.GetFloat("_PrimitiveTipRoundness");
            if (boundRoundness != 0f)
                failures.Add($"{shapeName}: negative tip roundness bound {boundRoundness:R}; the removed negative range must bind 0.");
            FerrofluidValidationRuntime.SetConfig(config, "FerrofluidPrimitiveTipRoundness", 0f);
            FerrofluidValidationRuntime.SetConfig(config, "FerrofluidPrimitiveTipAspectCorrection", 4f);
            runtime.Apply(config);
            float boundAspect = surface.GetFloat("_PrimitiveTipAspectCorrection");
            if (boundAspect != 4f)
                failures.Add($"{shapeName}: aspect correction bound {boundAspect:R}; the extended range must bind 4.");
        }

        private static float MaxPositionDifference(Color[] first, Color[] second)
        {
            float max = 0f;
            for (int i = 0; i < first.Length; i++)
                max = Mathf.Max(
                    max,
                    Mathf.Abs(first[i].r - second[i].r),
                    Mathf.Abs(first[i].g - second[i].g),
                    Mathf.Abs(first[i].b - second[i].b));
            return max;
        }

        private static void FillSpringState(FerrofluidValidationRuntime runtime, float spring)
        {
            RenderTexture current = (RenderTexture)runtime.Get("_springCurrent");
            RenderTexture next = (RenderTexture)runtime.Get("_springNext");
            Texture2D upload = new(current.width, current.height, TextureFormat.RGBAFloat, false, true);
            try
            {
                Color[] pixels = new Color[current.width * current.height];
                for (int i = 0; i < pixels.Length; i++)
                    pixels[i] = new Color(spring, 0f, 0f, 0f);
                upload.SetPixels(pixels);
                upload.Apply();
                Graphics.Blit(upload, current);
                Graphics.Blit(upload, next);
            }
            finally
            {
                Object.DestroyImmediate(upload);
            }
        }

        private static (float peak, float slope) MeasureApexSlope(string label, Color[] positions, Color[] basePositions, Vector3 axis)
        {
            if (positions == null || basePositions == null || positions.Length != basePositions.Length)
                throw new InvalidOperationException($"{label}: probe returned mismatched arrays; fixture invalid.");

            int count = positions.Length;
            float[] heights = new float[count];
            int peakIndex = -1;
            float peak = 0f;
            for (int i = 0; i < count; i++)
            {
                Color p = positions[i];
                Color b = basePositions[i];
                if (!float.IsFinite(p.r) || !float.IsFinite(p.g) || !float.IsFinite(p.b) || p.a <= 0.5f)
                    throw new InvalidOperationException($"{label}: position probe {i} is non-finite or undrawn; fixture invalid.");
                if (!float.IsFinite(b.r) || !float.IsFinite(b.g) || !float.IsFinite(b.b) || b.a <= 0.5f)
                    throw new InvalidOperationException($"{label}: base probe {i} is non-finite or undrawn; fixture invalid.");
                heights[i] = Vector3.Dot(new Vector3(p.r - b.r, p.g - b.g, p.b - b.b), axis);
                if (peakIndex < 0 || heights[i] > peak)
                {
                    peak = heights[i];
                    peakIndex = i;
                }
            }

            if (peakIndex < 0 || peak <= 0f)
                throw new InvalidOperationException($"{label}: projected peak {peak:R} is not positive; fixture invalid.");

            int px = peakIndex % Side - Half;
            int py = peakIndex / Side - Half;
            if (px <= -Half || px >= Half || py <= -Half || py >= Half)
                throw new InvalidOperationException($"{label}: peak vertex ({px},{py}) is not interior; fixture invalid.");

            List<int[]> faces = new();
            for (int qy = py - 1; qy <= py; qy++)
            {
                for (int qx = px - 1; qx <= px; qx++)
                {
                    int ll = GridIndex(qx, qy);
                    int lr = GridIndex(qx + 1, qy);
                    int ul = GridIndex(qx, qy + 1);
                    int ur = GridIndex(qx + 1, qy + 1);
                    int[] lower = { ll, lr, ul };
                    int[] upper = { lr, ur, ul };
                    if (Array.IndexOf(lower, peakIndex) >= 0)
                        faces.Add(lower);
                    if (Array.IndexOf(upper, peakIndex) >= 0)
                        faces.Add(upper);
                }
            }

            if (faces.Count != 6)
                throw new InvalidOperationException($"{label}: peak vertex has {faces.Count} incident faces, expected 6; fixture invalid.");

            Vector3 helper = Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right;
            Vector3 u = Vector3.Cross(helper, axis).normalized;
            Vector3 v = Vector3.Cross(axis, u);
            Vector3 basePeak = new(basePositions[peakIndex].r, basePositions[peakIndex].g, basePositions[peakIndex].b);
            float slopeSum = 0f;
            List<string> slopes = new();
            foreach (int[] face in faces)
            {
                Vector3 pa = Projected(face[0], basePositions, heights, basePeak, u, v);
                Vector3 pb = Projected(face[1], basePositions, heights, basePeak, u, v);
                Vector3 pc = Projected(face[2], basePositions, heights, basePeak, u, v);
                Vector3 n = Vector3.Cross(pb - pa, pc - pa);
                if (!(n.sqrMagnitude > 0f) || !float.IsFinite(n.x) || !float.IsFinite(n.y) || !float.IsFinite(n.z))
                    throw new InvalidOperationException($"{label}: incident face has zero or non-finite area; fixture invalid.");
                float slope = Mathf.Sqrt(n.x * n.x + n.y * n.y) / Mathf.Abs(n.z);
                if (!float.IsFinite(slope))
                    throw new InvalidOperationException($"{label}: incident face slope is non-finite; fixture invalid.");
                slopeSum += slope;
                slopes.Add(slope.ToString("R"));
            }

            float meanSlope = slopeSum / faces.Count;
            string ring = string.Empty;
            for (int ry = py - 1; ry <= py + 1; ry++)
            {
                for (int rx = px - 1; rx <= px + 1; rx++)
                    ring += (ring.Length == 0 ? string.Empty : ",") + heights[GridIndex(rx, ry)].ToString("R");
            }

            Debug.Log($"[FerrofluidTipApexValidation] {label}: peak={peak:R} peakIndex={peakIndex} meanSlope={meanSlope:R} slopes={string.Join(",", slopes)} ring={ring}");
            return (peak, meanSlope);
        }

        private static int GridIndex(int x, int y) => (y + Half) * Side + (x + Half);

        private static Vector3 Projected(int index, Color[] basePositions, float[] heights, Vector3 basePeak, Vector3 u, Vector3 v)
        {
            Vector3 radial = new(
                basePositions[index].r - basePeak.x,
                basePositions[index].g - basePeak.y,
                basePositions[index].b - basePeak.z);
            return new Vector3(Vector3.Dot(radial, u), Vector3.Dot(radial, v), heights[index]);
        }
    }
}

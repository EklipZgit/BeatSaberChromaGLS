using System;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChromaGLS.FerrofluidBundle
{
    // Captures raw final surface world positions for the fixed primitive tip profile through the
    // world-position probe pass on the production 448 vertex grid. Writes positions +
    // spike-disabled base positions per case under CGLS_TIPZERO_OUT so an external diff can prove
    // removing the tip controls changed nothing.
    internal static class FerrofluidTipControlValidation
    {
        private const int Grid = 448;
        private const int Half = 16;
        private const int Side = 2 * Half + 1;

        public static void Run() => FerrofluidValidationRunner.Run(typeof(FerrofluidTipControlValidation));

        private static void RunRuntime()
        {
            string outputRoot = Environment.GetEnvironmentVariable("CGLS_TIPZERO_OUT");
            if (string.IsNullOrEmpty(outputRoot))
                throw new InvalidOperationException("CGLS_TIPZERO_OUT must name the capture output directory.");
            Directory.CreateDirectory(outputRoot);
            foreach (string shapeName in new[] { "RoundedCube", "Sphere" })
                RunShape(shapeName, outputRoot);
        }

        private static void RunShape(string shapeName, string outputRoot)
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

            (float spring, float magnetStrength, string label)[] pending =
            {
                (0.44f, 0f, "spring044"),
                (1.37f, 0f, "spring137"),
                (0.44f, 1f, "spring044-magnet"),
            };
            Vector3 axis = Vector3.up;
            Vector3 tipBase = Vector3.zero;
            foreach ((float spring, float magnetStrength, string label) in pending)
            {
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
                    magnetStrength > 0f ? tipBase + (axis * 0.08f) : new Vector3(0f, 0f, -1000f),
                    Vector3.zero,
                    magnetStrength,
                    new Vector3(0f, 0f, -1000f),
                    0f,
                    Vector3.zero,
                    Vector3.zero,
                    1f);
                Color[] deformation = FerrofluidValidationRuntime.Read((Texture)runtime.Get("_siteDeformation"));
                axis = new Vector3(deformation[0].r, deformation[0].g, deformation[0].b).normalized;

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

                float peak = ValidateAndPeak(shapeName + " " + label, positions, basePositions, axis, out int peakIndex);
                tipBase = new Vector3(basePositions[peakIndex].r, basePositions[peakIndex].g, basePositions[peakIndex].b);
                WriteDump(Path.Combine(outputRoot, $"{shapeName}-{label}.bin"), positions, basePositions);
                Debug.Log($"[FerrofluidTipControlValidation] {shapeName} {label}: peak={peak:R} peakIndex={peakIndex} axis=({axis.x:R},{axis.y:R},{axis.z:R}) wrote {positions.Length} vertices");
            }
        }


        private static void WriteDump(string path, Color[] positions, Color[] basePositions)
        {
            using BinaryWriter writer = new(File.Create(path));
            writer.Write(positions.Length);
            foreach (Color c in positions)
            {
                writer.Write(c.r);
                writer.Write(c.g);
                writer.Write(c.b);
                writer.Write(c.a);
            }
            foreach (Color c in basePositions)
            {
                writer.Write(c.r);
                writer.Write(c.g);
                writer.Write(c.b);
                writer.Write(c.a);
            }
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

        private static float ValidateAndPeak(string label, Color[] positions, Color[] basePositions, Vector3 axis, out int peakIndex)
        {
            if (positions == null || basePositions == null || positions.Length != basePositions.Length)
                throw new InvalidOperationException($"{label}: probe returned mismatched arrays; fixture invalid.");

            peakIndex = -1;
            float peak = 0f;
            for (int i = 0; i < positions.Length; i++)
            {
                Color p = positions[i];
                Color b = basePositions[i];
                if (!float.IsFinite(p.r) || !float.IsFinite(p.g) || !float.IsFinite(p.b) || p.a <= 0.5f)
                    throw new InvalidOperationException($"{label}: position probe {i} is non-finite or undrawn; fixture invalid.");
                if (!float.IsFinite(b.r) || !float.IsFinite(b.g) || !float.IsFinite(b.b) || b.a <= 0.5f)
                    throw new InvalidOperationException($"{label}: base probe {i} is non-finite or undrawn; fixture invalid.");
                float height = Vector3.Dot(new Vector3(p.r - b.r, p.g - b.g, p.b - b.b), axis);
                if (peakIndex < 0 || height > peak)
                {
                    peak = height;
                    peakIndex = i;
                }
            }

            if (peakIndex < 0 || peak <= 0f)
                throw new InvalidOperationException($"{label}: projected peak {peak:R} is not positive; fixture invalid.");
            return peak;
        }
    }
}

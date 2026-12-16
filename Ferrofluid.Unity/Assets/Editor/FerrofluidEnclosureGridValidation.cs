using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ChromaGLS.FerrofluidBundle
{
    // GPU validation for the enclosure grid: proximity falloff, the 1.4 m cutoff, the rear seam,
    // stereo parallax, and capture-keyword suppression render through the real shader.
    internal static class FerrofluidEnclosureGridValidation
    {
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private const int Resolution = 512;
        private static readonly string CaptureDir = Path.Combine(
            Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..")),
            "Scratch",
            "enclosure-grid-validation");

        public static void Run() => FerrofluidValidationRunner.Run(typeof(FerrofluidEnclosureGridValidation));

        private static void RunRuntime()
        {
            List<Object> owned = new();
            bool previousKeyword = Shader.IsKeywordEnabled("FERROFLUID_ENVIRONMENT_CAPTURE");
            try
            {
                Directory.CreateDirectory(CaptureDir);
                if (Shader.IsKeywordEnabled("FERROFLUID_ENVIRONMENT_CAPTURE"))
                    Shader.DisableKeyword("FERROFLUID_ENVIRONMENT_CAPTURE");

                GameObject cameraObject = Own(new GameObject("Enclosure grid validation camera", typeof(Camera)), owned);
                Camera camera = cameraObject.GetComponent<Camera>();
                camera.enabled = false;
                camera.orthographic = false;
                camera.fieldOfView = 70f;
                camera.aspect = 1f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.clear;
                camera.nearClipPlane = 0.01f;
                camera.farClipPlane = 60f;
                RenderTexture target = Own(new RenderTexture(Resolution, Resolution, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear), owned);
                target.Create();
                camera.targetTexture = target;

                Assembly plugin = FerrofluidValidationRuntime.CreateConfig().GetType().Assembly;
                Type enclosureType = plugin.GetType("ChromaGLS.Settings.FerrofluidGrabEnclosure", true);
                Type gridType = plugin.GetType("ChromaGLS.Settings.FerrofluidEnclosureGrid", true);
                object enclosure = enclosureType.GetConstructor(
                    Instance,
                    null,
                    new[] { typeof(Vector3), typeof(float), typeof(Vector3), typeof(Vector3), typeof(float), typeof(float) },
                    null)!.Invoke(new object[] { Vector3.zero, 3f, new Vector3(0f, 0f, -5f), Vector3.forward, 0f, 2f });
                Shader shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/FerrofluidEnclosureGrid.shader");
                if (shader == null || !shader.isSupported)
                    throw new Exception("Assets/FerrofluidEnclosureGrid.shader must import and be supported.");

                object grid = Activator.CreateInstance(
                    gridType,
                    Instance | BindingFlags.CreateInstance,
                    null,
                    new object[] { enclosure, SceneManager.GetActiveScene(), shader },
                    null)!;
                try
                {
                    MethodInfo updateToys = gridType.GetMethod("UpdateToys", Instance)!;
                    void Update(Vector4[] toys, int count) => updateToys.Invoke(grid, new object[] { toys, count });

                    // 1. Toy resting against the front wall: bright opaque red lines with gaps
                    // along both scanline directions right next to it. The closeup distance keeps
                    // the anti-aliased lines wider than one pixel so peak brightness resolves.
                    camera.transform.SetPositionAndRotation(new Vector3(0f, 1.0f, 2.65f), Quaternion.LookRotation(Vector3.forward, Vector3.up));
                    Vector4[] toys = { new(0f, 1.0f, 3f - 0.275f, 0.275f) };
                    Update(toys, 1);
                    Color[] front = Render(camera, target);
                    SavePng("grid-front-closeup.png", target, owned);
                    float peakNear = SamplePeak(camera, front, new Vector3(0f, 1.0f, 3f), 4);
                    Check(peakNear > 0.9f, $"grid next to the toy must be bright red, got peak R={peakNear:F3}.");
                    int brightRow = MaxBrightRuns(camera, front, new Vector3(0f, 1.0f, 3f), rows: true);
                    int brightColumn = MaxBrightRuns(camera, front, new Vector3(0f, 1.0f, 3f), rows: false);
                    Check(brightRow >= 3, $"horizontal scanline must alternate vertical grid lines and gaps, got {brightRow} runs.");
                    Check(brightColumn >= 3, $"vertical scanline must alternate horizontal grid lines and gaps, got {brightColumn} runs.");
                    float redDominance = RedDominance(front);
                    Check(redDominance > 5f, $"lit pixels must be strongly red dominant, got ratio {redDominance:F2}.");
                    float bloomAlpha = MaxAlpha(front);
                    Check(bloomAlpha > 0.5f, $"glowing lines must carry the bloom alpha payload, got max A={bloomAlpha:F3}.");

                    // 2. Distance falloff along the wall from a wider framing with the 1.4 meter
                    // fade: 0.65 m of arc stays visibly lit but dimmer, 1.5 m of arc is dark.
                    camera.transform.SetPositionAndRotation(new Vector3(0f, 1.0f, -0.5f), Quaternion.LookRotation(Vector3.forward, Vector3.up));
                    camera.fieldOfView = 90f;
                    Color[] wide = Render(camera, target);
                    SavePng("grid-front-wide.png", target, owned);
                    float wideNear = SamplePeak(camera, wide, new Vector3(0f, 1.0f, 3f), 4);
                    float nearAngle = 0.65f / 3f;
                    Vector3 near2 = new(3f * Mathf.Sin(nearAngle), 1.0f, 3f * Mathf.Cos(nearAngle));
                    float peakFar = SamplePeak(camera, wide, near2, 4);
                    Check(peakFar > 0.01f, $"grid 0.65 m along the wall must still be lit, got {peakFar:F3}.");
                    Check(wideNear > peakFar * 1.5f, $"proximity must fade: near={wideNear:F3} far={peakFar:F3}.");
                    float darkAngle = 1.5f / 3f;
                    Vector3 dark = new(3f * Mathf.Sin(darkAngle), 1.0f, 3f * Mathf.Cos(darkAngle));
                    float peakDark = SamplePeak(camera, wide, dark, 4);
                    Check(peakDark < 0.005f, $"grid 1.5 m along the wall must be dark with the 1.4 meter fade, got {peakDark:F3}.");
                    camera.fieldOfView = 70f;

                    // 3. Toy 1.6 m of center distance from the front wall sits past the 1.4
                    // meter cutoff: visibility culling renders zero pixels.
                    camera.transform.SetPositionAndRotation(new Vector3(0f, 1.0f, 2.65f), Quaternion.LookRotation(Vector3.forward, Vector3.up));
                    Vector4[] distant = { new(0f, 1.0f, 1.4f, 0.275f) };
                    Update(distant, 1);
                    Color[] cutoff = Render(camera, target);
                    Check(CountNonZero(cutoff) == 0, $"toy 1.6 m from the front wall must render zero pixels, got {CountNonZero(cutoff)}.");

                    // 4. Rear seam symmetry: the toy rests against the rear center and the camera
                    // looks straight back, so the grid must mirror across the x = 0 seam.
                    camera.transform.SetPositionAndRotation(new Vector3(0f, 1.2f, -1.6f), Quaternion.LookRotation(new Vector3(0f, -0.05f, -1f), Vector3.up));
                    Vector4[] rear = { new(0f, 1.0f, -5f + 0.275f, 0.275f) };
                    Update(rear, 1);
                    Color[] rearPixels = Render(camera, target);
                    SavePng("grid-rear-seam.png", target, owned);
                    Check(CountNonZero(rearPixels) > 200, "rear wall must render the grid next to the rear toy.");
                    float asymmetry = MirrorAsymmetry(rearPixels);
                    Check(asymmetry < 0.05f, $"rear seam must render symmetrically across x = 0, asymmetry={asymmetry:F4}.");
                    int rearRow = MaxBrightRuns(camera, rearPixels, new Vector3(0f, 1.0f, -5f), rows: true);
                    Check(rearRow >= 3, $"rear scanline must keep alternating grid lines across the seam, got {rearRow} runs.");

                    // 5. Stereo parallax: both eyes render the grid with a horizontal shift.
                    camera.transform.SetPositionAndRotation(new Vector3(-0.032f, 1.0f, 2.65f), Quaternion.LookRotation(Vector3.forward, Vector3.up));
                    Update(toys, 1);
                    Color[] leftEye = Render(camera, target);
                    SavePng("grid-left-eye.png", target, owned);
                    camera.transform.SetPositionAndRotation(new Vector3(0.032f, 1.0f, 2.65f), Quaternion.LookRotation(Vector3.forward, Vector3.up));
                    Color[] rightEye = Render(camera, target);
                    SavePng("grid-right-eye.png", target, owned);
                    Check(CountNonZero(leftEye) > 200, "left eye must render the grid.");
                    Check(CountNonZero(rightEye) > 200, "right eye must render the grid.");
                    float leftCentroid = HorizontalCentroid(leftEye);
                    float rightCentroid = HorizontalCentroid(rightEye);
                    Check(Mathf.Abs(leftCentroid - rightCentroid) > 0.5f, $"eyes must parallax horizontally, left={leftCentroid:F2} right={rightCentroid:F2}.");

                    // 6. The environment-capture keyword suppresses the grid completely.
                    Shader.EnableKeyword("FERROFLUID_ENVIRONMENT_CAPTURE");
                    try
                    {
                        Color[] suppressed = Render(camera, target);
                        Check(CountNonZero(suppressed) == 0, $"capture keyword must suppress the grid, got {CountNonZero(suppressed)} pixels.");
                    }
                    finally
                    {
                        Shader.DisableKeyword("FERROFLUID_ENVIRONMENT_CAPTURE");
                    }

                    // 8. A cyan menu light strip crossing the front wall diagonally: the core
                    // writes depth first (2997), so its in-front half occludes the grid while
                    // the past-wall half sits under the freshly drawn red lines.
                    camera.transform.SetPositionAndRotation(new Vector3(0f, 1.0f, 1.8f), Quaternion.LookRotation(Vector3.forward, Vector3.up));
                    GameObject strip = CreateCyanMenuLightStrip(plugin, owned);
                    Update(toys, 1);
                    Color[] intersection = Render(camera, target);
                    SavePng("grid-menu-light-intersection.png", target, owned);

                    // In-front half at x = -0.4 (strip z = 2.87, in front of the z = 3 wall):
                    // cyan replaces everything, including any red grid behind it.
                    float frontRed = SamplePeak(camera, intersection, new Vector3(-0.4f, 1.0f, 2.87f), 2);
                    float frontCyan = SampleCyanPeak(camera, intersection, new Vector3(-0.4f, 1.0f, 2.87f), 2);
                    Check(frontRed < 0.05f, $"in-front menu light must occlude the red grid, got R={frontRed:F3}.");
                    Check(frontCyan > 0.3f, $"in-front menu light must render bright cyan, got min(G,B)={frontCyan:F3}.");

                    // Past-wall half at x = +0.4 (strip z = 3.13, behind the wall): red grid
                    // lines draw over the cyan strip while cyan survives in the gaps.
                    float pastRed = ScanRedPeak(camera, intersection, new Vector3(0.3f, 1.0f, 3.1f));
                    float pastCyan = SampleCyanPeak(camera, intersection, new Vector3(0.3f, 1.0f, 3.1f), 3);
                    Check(pastRed > 0.3f, $"red grid lines must render on top of the past-wall menu light, got peak R={pastRed:F3}.");
                    Check(pastCyan > 0.2f, $"cyan must survive in the gaps between grid lines, got min(G,B)={pastCyan:F3}.");
                    strip.SetActive(false);

                    // 9. Real single-pass-instanced stereo against the shader inside the shipped
                    // ferrofluid-windows.bundle: ONE instanced draw into a two-slice texture
                    // array must light both eyes with distinct per-eye views.
                    camera.transform.SetPositionAndRotation(new Vector3(0f, 1.0f, 2.65f), Quaternion.LookRotation(Vector3.forward, Vector3.up));
                    Update(toys, 1);
                    (int Lit, float Peak, float Centroid)[] offVariant;
                    (int Lit, float Peak, float Centroid)[] onVariant;
                    string shaderInfo;
                    string bundlePath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "ChromaGLS", "Settings", "ferrofluid-windows.bundle"));
                    AssetBundle bundle = AssetBundle.LoadFromFile(bundlePath);
                    try
                    {
                        Check(bundle != null, "shipped ferrofluid-windows.bundle must load.");
                        Shader bundleShader = bundle!.LoadAsset<Shader>("assets/ferrofluidenclosuregrid.shader");
                        Check(bundleShader != null, "bundle must contain assets/ferrofluidenclosuregrid.shader.");
                        Check(bundleShader!.isSupported, "bundled enclosure grid shader must be supported.");
                        shaderInfo = $"shader={bundleShader.name}";
                        object spiGrid = Activator.CreateInstance(
                            gridType,
                            Instance | BindingFlags.CreateInstance,
                            null,
                            new object[] { enclosure, SceneManager.GetActiveScene(), bundleShader },
                            null)!;
                        try
                        {
                            updateToys.Invoke(spiGrid, new object[] { toys, 1 });
                            MeshRenderer spiRenderer = (MeshRenderer)gridType.GetField("_renderer", Instance)!.GetValue(spiGrid)!;
                            Check(spiRenderer.enabled, "SPI grid renderer must be enabled next to the wall toy.");

                            // Control variant first: instancing disabled on a cloned material.
                            Material control = new(spiRenderer.sharedMaterial) { enableInstancing = false };
                            owned.Add(control);
                            offVariant = RenderSpiEyePair(camera, spiRenderer, control, owned, null, null);
                            onVariant = RenderSpiEyePair(camera, spiRenderer, spiRenderer.sharedMaterial, owned, "grid-spi-left-eye.png", "grid-spi-right-eye.png");
                        }
                        finally
                        {
                            (spiGrid as IDisposable)?.Dispose();
                        }
                    }
                    finally
                    {
                        if (bundle != null)
                            bundle.Unload(true);
                    }

                    for (int eye = 0; eye < 2; eye++)
                    {
                        Check(onVariant[eye].Lit > 200, $"SPI slice {eye} must render the grid, got {onVariant[eye].Lit} lit pixels (no-instancing control: {offVariant[eye].Lit}, {shaderInfo}).");
                        Check(onVariant[eye].Peak > 0.9f, $"SPI slice {eye} must be bright red, got peak R={onVariant[eye].Peak:F3}.");
                    }

                    float spiShift = Mathf.Abs(onVariant[0].Centroid - onVariant[1].Centroid);
                    Check(spiShift > 15f, $"SPI slice center-band brightest columns must parallax horizontally, left={onVariant[0].Centroid:F2} right={onVariant[1].Centroid:F2}.");

                    // Disposal must leave zero pixels behind.
                    (grid as IDisposable)!.Dispose();
                    grid = null!;
                    Color[] cleared = Render(camera, target);
                    Check(CountNonZero(cleared) == 0, "disposing the grid must remove every rendered pixel.");

                    Debug.Log($"[FerrofluidEnclosureGridValidation] PASS: proximity glow peak={peakNear:F3}, scanline alternation ({brightRow}x{brightColumn} runs), falloff near={wideNear:F3} far={peakFar:F3}, 1.4 m cutoff, menu light occlusion (front R={frontRed:F3}, past-wall red peak={pastRed:F3}), rear seam asymmetry={asymmetry:F4}, stereo parallax={Mathf.Abs(leftCentroid - rightCentroid):F2}px, SPI stereo (slices {onVariant[0].Lit}/{onVariant[1].Lit} lit, shift {spiShift:F2}px, control {offVariant[0].Lit}/{offVariant[1].Lit}), capture suppression, disposal. Captures in {CaptureDir}");
                }
                finally
                {
                    (grid as IDisposable)?.Dispose();
                }
            }
            finally
            {
                if (previousKeyword)
                    Shader.EnableKeyword("FERROFLUID_ENVIRONMENT_CAPTURE");
                else
                    Shader.DisableKeyword("FERROFLUID_ENVIRONMENT_CAPTURE");
                for (int index = owned.Count - 1; index >= 0; index--)
                    Object.DestroyImmediate(owned[index]);
            }
        }

        private static T Own<T>(T item, List<Object> owned)
            where T : Object
        {
            owned.Add(item);
            return item;
        }

        private static Color[] Render(Camera camera, RenderTexture target)
        {
            camera.Render();
            return FerrofluidValidationRuntime.Read(target);
        }

        private static float SamplePeak(Camera camera, Color[] pixels, Vector3 world, int radius)
        {
            Vector3 viewport = camera.WorldToViewportPoint(world);
            int cu = Mathf.Clamp(Mathf.RoundToInt(viewport.x * (Resolution - 1)), 0, Resolution - 1);
            int cv = Mathf.Clamp(Mathf.RoundToInt(viewport.y * (Resolution - 1)), 0, Resolution - 1);
            float peak = 0f;
            for (int v = Mathf.Max(0, cv - radius); v <= Mathf.Min(Resolution - 1, cv + radius); v++)
            {
                for (int u = Mathf.Max(0, cu - radius); u <= Mathf.Min(Resolution - 1, cu + radius); u++)
                    peak = Mathf.Max(peak, pixels[(v * Resolution) + u].r);
            }

            return peak;
        }

        // Scanlines exactly on a grid line stay lit end to end, so the alternation check scans a
        // small window of rows or columns around the projection and keeps the best run count.
        private static int MaxBrightRuns(Camera camera, Color[] pixels, Vector3 world, bool rows)
        {
            Vector3 viewport = camera.WorldToViewportPoint(world);
            int centerU = Mathf.Clamp(Mathf.RoundToInt(viewport.x * (Resolution - 1)), 0, Resolution - 1);
            int centerV = Mathf.Clamp(Mathf.RoundToInt(viewport.y * (Resolution - 1)), 0, Resolution - 1);
            int best = 0;
            for (int offset = -8; offset <= 8; offset += 2)
            {
                float[] scanline = new float[Resolution];
                if (rows)
                {
                    int v = Mathf.Clamp(centerV + offset, 0, Resolution - 1);
                    for (int u = 0; u < Resolution; u++)
                        scanline[u] = pixels[(v * Resolution) + u].r;
                }
                else
                {
                    int u = Mathf.Clamp(centerU + offset, 0, Resolution - 1);
                    for (int v = 0; v < Resolution; v++)
                        scanline[v] = pixels[(v * Resolution) + u].r;
                }

                best = Mathf.Max(best, CountBrightRuns(scanline));
            }

            return best;
        }

        private static int CountBrightRuns(float[] scanline)
        {
            int runs = 0;
            bool lit = false;
            foreach (float value in scanline)
            {
                bool bright = value > 0.25f;
                if (bright && !lit)
                    runs++;
                lit = bright;
            }

            return runs;
        }

        private static int CountNonZero(Color[] pixels)
        {
            int count = 0;
            foreach (Color pixel in pixels)
            {
                if (pixel.r > 0.01f || pixel.g > 0.01f || pixel.b > 0.01f || pixel.a > 0.01f)
                    count++;
            }

            return count;
        }

        private static float RedDominance(Color[] pixels)
        {
            float worst = float.PositiveInfinity;
            foreach (Color pixel in pixels)
            {
                if (pixel.r < 0.2f)
                    continue;
                float others = Mathf.Max(pixel.g, pixel.b);
                if (others <= 0.0001f)
                    continue;
                worst = Mathf.Min(worst, pixel.r / others);
            }

            return float.IsPositiveInfinity(worst) ? 0f : worst;
        }

        private static float MaxAlpha(Color[] pixels)
        {
            float alpha = 0f;
            foreach (Color pixel in pixels)
                alpha = Mathf.Max(alpha, pixel.a);
            return alpha;
        }

        private static float MirrorAsymmetry(Color[] pixels)
        {
            float total = 0f;
            float difference = 0f;
            for (int v = 0; v < Resolution; v++)
            {
                for (int u = 0; u < Resolution / 2; u++)
                {
                    float left = pixels[(v * Resolution) + u].r;
                    float right = pixels[(v * Resolution) + (Resolution - 1 - u)].r;
                    difference += Mathf.Abs(left - right);
                    total += Mathf.Max(left, right);
                }
            }

            return total > 0.0001f ? difference / total : 0f;
        }

        private static float HorizontalCentroid(Color[] pixels)
        {
            float weighted = 0f;
            float total = 0f;
            for (int v = 0; v < Resolution; v++)
            {
                for (int u = 0; u < Resolution; u++)
                {
                    float r = pixels[(v * Resolution) + u].r;
                    weighted += u * r;
                    total += r;
                }
            }

            return total > 0.0001f ? weighted / total : 0f;
        }

        private static float SampleCyanPeak(Camera camera, Color[] pixels, Vector3 world, int radius)
        {
            Vector3 viewport = camera.WorldToViewportPoint(world);
            int cu = Mathf.Clamp(Mathf.RoundToInt(viewport.x * (Resolution - 1)), 0, Resolution - 1);
            int cv = Mathf.Clamp(Mathf.RoundToInt(viewport.y * (Resolution - 1)), 0, Resolution - 1);
            float peak = 0f;
            for (int v = Mathf.Max(0, cv - radius); v <= Mathf.Min(Resolution - 1, cv + radius); v++)
            {
                for (int u = Mathf.Max(0, cu - radius); u <= Mathf.Min(Resolution - 1, cu + radius); u++)
                    peak = Mathf.Max(peak, Mathf.Min(pixels[(v * Resolution) + u].g, pixels[(v * Resolution) + u].b));
            }

            return peak;
        }

        // Grid lines are thin, so the past-wall check scans a horizontal window for the
        // strongest red-dominant pixel instead of requiring one exact texel.
        private static float ScanRedPeak(Camera camera, Color[] pixels, Vector3 world)
        {
            Vector3 viewport = camera.WorldToViewportPoint(world);
            int cu = Mathf.Clamp(Mathf.RoundToInt(viewport.x * (Resolution - 1)), 0, Resolution - 1);
            int cv = Mathf.Clamp(Mathf.RoundToInt(viewport.y * (Resolution - 1)), 0, Resolution - 1);
            float peak = 0f;
            for (int v = Mathf.Max(0, cv - 12); v <= Mathf.Min(Resolution - 1, cv + 12); v++)
            {
                for (int u = Mathf.Max(0, cu - 12); u <= Mathf.Min(Resolution - 1, cu + 12); u++)
                {
                    Color pixel = pixels[(v * Resolution) + u];
                    if (pixel.r > 0.25f && pixel.r > pixel.g * 1.5f && pixel.r > pixel.b * 1.5f)
                        peak = Mathf.Max(peak, pixel.r);
                }
            }

            return peak;
        }

        // A flat cyan strip crossing the front wall diagonally with production material state:
        // coverage material first, then the MenuLightRenderer core material at its real queue.
        private static GameObject CreateCyanMenuLightStrip(Assembly plugin, List<Object> owned)
        {
            Type settingsType = plugin.GetType("ChromaGLS.Settings.ParabolicFloorLightSettings", true);
            Type rendererType = plugin.GetType("ChromaGLS.Settings.MenuLightRenderer", true);
            object appearance = settingsType.GetField("Default", Static)!.GetValue(null)!;
            foreach ((string field, float amount) in new[]
            {
                ("Brightness", 0.5f), ("Red", 0f), ("Green", 1f), ("Blue", 1f),
            })
            {
                appearance = settingsType.GetMethod("With" + field, Instance)!.Invoke(appearance, new object[] { amount });
            }

            Shader reference = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Editor/MenuLightCompositionReference.shader");
            Shader occlusionShader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/MenuLightCoreOcclusion.shader");
            Material core = (Material)rendererType.GetMethod("CreateCoreMaterial", Static)!
                .Invoke(null, new object[] { reference, appearance })!;
            Material coverage = new(occlusionShader)
            {
                renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent - 3,
            };
            owned.Add(core);
            owned.Add(coverage);

            Vector2 patternless = new(1.6103515625f, 0.9990234375f);
            Vector3[] corners =
            {
                new(-1.5f, 0.85f, 2.5f),
                new(-1.5f, 1.15f, 2.5f),
                new(1.5f, 0.85f, 3.5f),
                new(1.5f, 1.15f, 3.5f),
            };
            Mesh mesh = new()
            {
                name = "Menu light intersection strip",
                vertices = corners,
                uv = new[] { patternless, patternless, patternless, patternless },
                colors32 = new[]
                {
                    (Color32)Color.white, (Color32)Color.white, (Color32)Color.white, (Color32)Color.white,
                },
                // Both windings keep the strip visible from either side under cull-back materials.
                triangles = new[] { 0, 1, 2, 2, 1, 3, 2, 1, 0, 3, 1, 2 },
            };
            mesh.RecalculateBounds();
            owned.Add(mesh);

            GameObject strip = new("Menu light intersection strip", typeof(MeshFilter), typeof(MeshRenderer));
            strip.GetComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = strip.GetComponent<MeshRenderer>();
            renderer.sharedMaterials = new[] { coverage, core };
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            owned.Add(strip);
            return strip;
        }

        // One single-pass-instanced draw into a two-slice texture array following the exact
        // FerrofluidStereoCapture pattern: UnityStereoGlobals constant buffer, instance
        // multiplier two, STEREO_INSTANCING_ON. Returns per-slice (lit, peak, centroid) stats.
        private static (int Lit, float Peak, float Centroid)[] RenderSpiEyePair(Camera framing, Renderer renderer, Material material, List<Object> owned, string? leftName, string? rightName)
        {
            RenderTextureDescriptor descriptor = new(Resolution, Resolution, RenderTextureFormat.ARGB32, 24)
            {
                dimension = TextureDimension.Tex2DArray,
                volumeDepth = 2,
                msaaSamples = 1,
                sRGB = false,
            };
            RenderTexture array = Own(new RenderTexture(descriptor), owned);
            array.Create();

            Matrix4x4[] views = new Matrix4x4[2];
            Matrix4x4[] projections = new Matrix4x4[2];
            Matrix4x4[] viewProjections = new Matrix4x4[2];
            Matrix4x4[] inverseViews = new Matrix4x4[2];
            Matrix4x4[] inverseProjections = new Matrix4x4[2];
            Vector4[] positions = new Vector4[2];
            Vector3 basePosition = framing.transform.position;
            for (int eye = 0; eye < 2; eye++)
            {
                framing.transform.position = basePosition + new Vector3(eye == 0 ? -0.032f : 0.032f, 0f, 0f);
                views[eye] = framing.worldToCameraMatrix;
                inverseViews[eye] = views[eye].inverse;
                projections[eye] = GL.GetGPUProjectionMatrix(framing.projectionMatrix, true);
                inverseProjections[eye] = projections[eye].inverse;
                viewProjections[eye] = projections[eye] * views[eye];
                positions[eye] = inverseViews[eye].GetColumn(3);
            }

            framing.transform.position = basePosition;

            // UnityShaderVariables.cginc packs eight pairs of matrices, two camera positions, and
            // two scale/offset vectors in UnityStereoGlobals.
            Vector4[] constants = new Vector4[68];
            int constantIndex = 0;
            foreach (Matrix4x4[] matrices in new[] { projections, views, inverseViews, viewProjections, projections, inverseProjections, views, inverseViews })
            {
                foreach (Matrix4x4 matrix in matrices)
                {
                    for (int column = 0; column < 4; column++)
                        constants[constantIndex++] = matrix.GetColumn(column);
                }
            }

            constants[64] = positions[0];
            constants[65] = positions[1];
            constants[66] = new Vector4(1f, 1f, 0f, 0f);
            constants[67] = new Vector4(1f, 1f, 0f, 0f);

            using (GraphicsBuffer stereoConstants = new(GraphicsBuffer.Target.Constant, constants.Length, 16))
            using (CommandBuffer commands = new() { name = "Enclosure grid SPI validation" })
            {
                stereoConstants.SetData(constants);
                commands.SetRenderTarget(new RenderTargetIdentifier(array), 0, CubemapFace.Unknown, -1);
                commands.SetViewport(new Rect(0f, 0f, Resolution, Resolution));
                commands.ClearRenderTarget(true, true, Color.clear);
                commands.SetViewProjectionMatrices(views[0], projections[0]);
                commands.EnableShaderKeyword("STEREO_INSTANCING_ON");
                commands.SetSinglePassStereo(SinglePassStereoMode.Instancing);
                commands.SetGlobalConstantBuffer(stereoConstants, Shader.PropertyToID("UnityStereoGlobals"), 0, constants.Length * 16);
                commands.SetInstanceMultiplier(2);
                commands.DrawRenderer(renderer, material, 0, 0);
                commands.SetInstanceMultiplier(1);
                commands.SetSinglePassStereo(SinglePassStereoMode.None);
                commands.DisableShaderKeyword("STEREO_INSTANCING_ON");
                Graphics.ExecuteCommandBuffer(commands);
            }

            AsyncGPUReadbackRequest readback = AsyncGPUReadback.Request(array, 0, TextureFormat.RGBA32);
            readback.WaitForCompletion();
            (int Lit, float Peak, float Centroid)[] stats = new (int, float, float)[2];
            for (int eye = 0; eye < 2; eye++)
            {
                Unity.Collections.NativeArray<Color32> pixels = readback.GetData<Color32>(eye);
                int lit = 0;
                float peak = 0f;
                Color32[] copy = new Color32[pixels.Length];
                for (int index = 0; index < pixels.Length; index++)
                {
                    Color32 pixel = pixels[index];
                    copy[index] = pixel;
                    float red = pixel.r / 255f;
                    if (pixel.r > 50 && pixel.r > pixel.g * 2 && pixel.r > pixel.b * 2)
                        lit++;
                    peak = Mathf.Max(peak, red);
                }

                int bandPeakColumn = 0;
                float bandPeakSum = 0f;
                int row0 = (Resolution / 2) - 80;
                int row1 = (Resolution / 2) + 80;
                for (int u = 0; u < Resolution; u++)
                {
                    float columnSum = 0f;
                    for (int v = row0; v < row1; v++)
                        columnSum += copy[(v * Resolution) + u].r / 255f;
                    if (columnSum > bandPeakSum)
                    {
                        bandPeakSum = columnSum;
                        bandPeakColumn = u;
                    }
                }

                stats[eye] = (lit, peak, bandPeakColumn);
                string? name = eye == 0 ? leftName : rightName;
                if (name != null)
                {
                    Texture2D png = new(Resolution, Resolution, TextureFormat.RGBA32, false);
                    png.SetPixels32(copy);
                    png.Apply();
                    File.WriteAllBytes(Path.Combine(CaptureDir, name), png.EncodeToPNG());
                    Object.DestroyImmediate(png);
                }
            }

            return stats;
        }

        private static void SavePng(string name, RenderTexture target, List<Object> owned)
        {
            Color[] pixels = FerrofluidValidationRuntime.Read(target);
            Texture2D image = new(Resolution, Resolution, TextureFormat.RGBA32, false, true);
            owned.Add(image);
            image.SetPixels(pixels);
            image.Apply();
            File.WriteAllBytes(Path.Combine(CaptureDir, name), image.EncodeToPNG());
        }

        private static void Check(bool condition, string message)
        {
            if (!condition)
                throw new Exception(message);
        }
    }
}

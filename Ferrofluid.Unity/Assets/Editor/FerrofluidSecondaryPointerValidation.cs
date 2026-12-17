using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ChromaGLS.FerrofluidBundle
{
    // GPU validation for the fade-capable secondary pointer: opacity attenuation, the hard zero
    // cutoff, along-beam fading, capture-keyword suppression, and real single-pass-instanced
    // stereo against the shader inside the shipped ferrofluid-windows.bundle.
    internal static class FerrofluidSecondaryPointerValidation
    {
        private const int Resolution = 512;
        private static readonly string CaptureDir = Path.Combine(
            Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..")),
            "Scratch",
            "secondary-pointer-validation");

        public static void Run() => FerrofluidValidationRunner.Run(typeof(FerrofluidSecondaryPointerValidation));

        private static void RunRuntime()
        {
            List<Object> owned = new();
            bool previousKeyword = Shader.IsKeywordEnabled("FERROFLUID_ENVIRONMENT_CAPTURE");
            try
            {
                Directory.CreateDirectory(CaptureDir);
                if (Shader.IsKeywordEnabled("FERROFLUID_ENVIRONMENT_CAPTURE"))
                    Shader.DisableKeyword("FERROFLUID_ENVIRONMENT_CAPTURE");

                Shader shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/FerrofluidSecondaryPointer.shader");
                if (shader == null || !shader.isSupported)
                    throw new Exception("Assets/FerrofluidSecondaryPointer.shader must import and be supported.");

                GameObject cameraObject = Own(new GameObject("Secondary pointer validation camera", typeof(Camera)), owned);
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

                // Side-on framing of a 3 meter beam rotated to lie along +X: the handle sits on
                // the left half of the frame and the tip on the right, while the SPI eye offset
                // along world X stays perpendicular to the +Z view direction for real parallax.
                camera.transform.SetPositionAndRotation(new Vector3(1.5f, 0f, -2.4f), Quaternion.LookRotation(Vector3.forward, Vector3.up));

                Mesh beamMesh = Own(CreateBeamMesh(), owned);
                Material material = Own(new Material(shader)
                {
                    hideFlags = HideFlags.DontSave,
                    enableInstancing = true,
                }, owned);
                material.SetColor(Shader.PropertyToID("_Color"), new Color(0.1254902f, 0.7529412f, 1f, 0.5019608f));
                material.SetFloat(Shader.PropertyToID("_Opacity"), 1f);

                GameObject beamObject = Own(new GameObject("Secondary pointer beam", typeof(MeshFilter), typeof(MeshRenderer)), owned);
                beamObject.GetComponent<MeshFilter>().sharedMesh = beamMesh;
                MeshRenderer beamRenderer = beamObject.GetComponent<MeshRenderer>();
                beamRenderer.sharedMaterial = material;
                beamRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                beamRenderer.receiveShadows = false;
                beamObject.transform.localScale = new Vector3(0.02f, 0.02f, 3f);
                beamObject.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                MaterialPropertyBlock block = new();

                // 1. Full-opacity hit beam (fade start epsilon): bright blue-dominant glow along
                // the whole beam, handle and tip both lit.
                block.SetFloat(Shader.PropertyToID("_FadeStartNormalizedDistance"), Mathf.Epsilon);
                block.SetFloat(Shader.PropertyToID("_Opacity"), 1f);
                beamRenderer.SetPropertyBlock(block);
                Color[] full = Render(camera, target);
                int fullLit = CountBlueLit(full);
                float fullPeak = PeakBlue(full);
                float fullMean = MeanLuminance(full);
                Check(fullLit > 200, $"opacity 1 beam must render broadly, got {fullLit} lit pixels.");
                Check(fullPeak > 0.8f, $"opacity 1 beam must be bright blue, got peak B={fullPeak:F3}.");
                float handleBrightness = SampleRegionLuminance(camera, full, new Vector3(0.3f, 0f, 0f), 4);
                float tipBrightness = SampleRegionLuminance(camera, full, new Vector3(2.7f, 0f, 0f), 4);
                Check(handleBrightness > 0.15f, $"hit beam handle must be lit, got {handleBrightness:F3}.");
                Check(tipBrightness > 0.15f, $"hit beam tip must stay lit with epsilon fade start, got {tipBrightness:F3}.");

                // 2. Opacity 0.5 attenuates both the visible beam and the bloom alpha payload.
                block.SetFloat(Shader.PropertyToID("_Opacity"), 0.5f);
                beamRenderer.SetPropertyBlock(block);
                Color[] half = Render(camera, target);
                float halfMean = MeanLuminance(half);
                float halfAlpha = MaxAlpha(half);
                float fullAlpha = MaxAlpha(full);
                Check(halfMean > fullMean * 0.3f && halfMean < fullMean * 0.7f, $"opacity 0.5 must roughly halve beam luminance, full={fullMean:F4} half={halfMean:F4}.");
                Check(halfAlpha < fullAlpha * 0.75f, $"opacity 0.5 must attenuate the bloom alpha payload, full={fullAlpha:F3} half={halfAlpha:F3}.");

                // Combined comparison capture: full beam on the upper half, half beam below.
                beamObject.transform.localPosition = new Vector3(0f, 0.08f, 0f);
                block.SetFloat(Shader.PropertyToID("_Opacity"), 1f);
                beamRenderer.SetPropertyBlock(block);
                GameObject halfBeamObject = Own(new GameObject("Half opacity beam", typeof(MeshFilter), typeof(MeshRenderer)), owned);
                halfBeamObject.GetComponent<MeshFilter>().sharedMesh = beamMesh;
                MeshRenderer halfRenderer = halfBeamObject.GetComponent<MeshRenderer>();
                halfRenderer.sharedMaterial = material;
                halfRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                halfBeamObject.transform.localScale = new Vector3(0.02f, 0.02f, 3f);
                halfBeamObject.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                halfBeamObject.transform.localPosition = new Vector3(0f, -0.08f, 0f);
                MaterialPropertyBlock halfBlock = new();
                halfBlock.SetFloat(Shader.PropertyToID("_FadeStartNormalizedDistance"), Mathf.Epsilon);
                halfBlock.SetFloat(Shader.PropertyToID("_Opacity"), 0.5f);
                halfRenderer.SetPropertyBlock(halfBlock);
                Render(camera, target);
                SavePng("pointer-opacity-comparison.png", target, owned);
                halfBeamObject.SetActive(false);
                beamObject.transform.localPosition = Vector3.zero;

                // 3. Opacity zero discards every pixel: zero RGB and zero bloom alpha ghosting.
                block.SetFloat(Shader.PropertyToID("_Opacity"), 0f);
                beamRenderer.SetPropertyBlock(block);
                Color[] zero = Render(camera, target);
                Check(CountNonZero(zero) == 0, $"opacity 0 must render zero pixels, got {CountNonZero(zero)}.");
                Check(MaxAlpha(zero) < 0.001f, $"opacity 0 must not leak bloom alpha, got {MaxAlpha(zero):F4}.");

                // 4. Fade start 1.0 (free beam): brightness ramps down smoothly from the handle
                // towards the tip.
                block.SetFloat(Shader.PropertyToID("_Opacity"), 1f);
                block.SetFloat(Shader.PropertyToID("_FadeStartNormalizedDistance"), 1f);
                beamRenderer.SetPropertyBlock(block);
                Color[] fading = Render(camera, target);
                float fadeHandle = SampleRegionLuminance(camera, fading, new Vector3(0.3f, 0f, 0f), 4);
                float fadeMiddle = SampleRegionLuminance(camera, fading, new Vector3(1.5f, 0f, 0f), 4);
                float fadeTip = SampleRegionLuminance(camera, fading, new Vector3(2.7f, 0f, 0f), 4);
                Check(fadeHandle > fadeMiddle * 1.5f, $"free beam must fade along its length, handle={fadeHandle:F3} middle={fadeMiddle:F3}.");
                Check(fadeMiddle > fadeTip * 1.2f, $"free beam tip must be dimmer than the middle, middle={fadeMiddle:F3} tip={fadeTip:F3}.");
                Check(fadeTip < fadeHandle * 0.25f, $"free beam tip must nearly vanish, handle={fadeHandle:F3} tip={fadeTip:F3}.");

                // 5. The environment-capture keyword suppresses the beam completely.
                Shader.EnableKeyword("FERROFLUID_ENVIRONMENT_CAPTURE");
                try
                {
                    Color[] suppressed = Render(camera, target);
                    Check(CountNonZero(suppressed) == 0, $"capture keyword must suppress the beam, got {CountNonZero(suppressed)} pixels.");
                }
                finally
                {
                    Shader.DisableKeyword("FERROFLUID_ENVIRONMENT_CAPTURE");
                }

                // 6. Real single-pass-instanced stereo against the shader inside the shipped
                // bundle: ONE instanced draw into a two-slice texture array must light both eyes
                // with distinct per-eye views.
                block.SetFloat(Shader.PropertyToID("_FadeStartNormalizedDistance"), Mathf.Epsilon);
                beamRenderer.SetPropertyBlock(block);
                string bundlePath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "ChromaGLS", "Settings", "ferrofluid-windows.bundle"));
                AssetBundle bundle = AssetBundle.LoadFromFile(bundlePath);
                (int Lit, float Peak, float Centroid)[] slices;
                try
                {
                    Check(bundle != null, "shipped ferrofluid-windows.bundle must load.");
                    Shader bundleShader = bundle!.LoadAsset<Shader>("assets/ferrofluidsecondarypointer.shader");
                    Check(bundleShader != null, "bundle must contain assets/ferrofluidsecondarypointer.shader.");
                    Check(bundleShader!.isSupported, "bundled secondary pointer shader must be supported.");
                    Material bundleMaterial = Own(new Material(bundleShader)
                    {
                        hideFlags = HideFlags.DontSave,
                        enableInstancing = true,
                    }, owned);
                    bundleMaterial.SetColor(Shader.PropertyToID("_Color"), new Color(0.1254902f, 0.7529412f, 1f, 0.5019608f));
                    bundleMaterial.SetFloat(Shader.PropertyToID("_Opacity"), 1f);
                    bundleMaterial.SetFloat(Shader.PropertyToID("_FadeStartNormalizedDistance"), Mathf.Epsilon);
                    slices = RenderSpiEyePair(camera, beamRenderer, bundleMaterial, owned, "pointer-spi-left-eye.png", "pointer-spi-right-eye.png");
                }
                finally
                {
                    if (bundle != null)
                        bundle.Unload(true);
                }

                for (int eye = 0; eye < 2; eye++)
                {
                    Check(slices[eye].Lit > 200, $"SPI slice {eye} must render the beam, got {slices[eye].Lit} lit pixels.");
                    Check(slices[eye].Peak > 0.7f, $"SPI slice {eye} must be bright blue, got peak B={slices[eye].Peak:F3}.");
                }

                float spiShift = Mathf.Abs(slices[0].Centroid - slices[1].Centroid);
                Check(spiShift > 1f, $"SPI slice centroids must parallax horizontally, left={slices[0].Centroid:F2} right={slices[1].Centroid:F2}.");

                Debug.Log($"[FerrofluidSecondaryPointerValidation] PASS: opacity 1 (lit={fullLit}, peak B={fullPeak:F3}, mean={fullMean:F4}), opacity 0.5 attenuation (mean={halfMean:F4}, alpha {fullAlpha:F3}->{halfAlpha:F3}), opacity 0 exact zero, free-beam fade (handle={fadeHandle:F3} middle={fadeMiddle:F3} tip={fadeTip:F3}), capture suppression, SPI stereo (slices {slices[0].Lit}/{slices[1].Lit} lit, shift {spiShift:F2}px). Captures in {CaptureDir}");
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

        // Unit-length beam matching Beat Saber's VRLaserPointer convention: a cross of two quads
        // extruded one meter along +Z with vertex color r = 0 at the handle and r = 1 at the tip.
        private static Mesh CreateBeamMesh()
        {
            List<Vector3> vertices = new();
            List<Color> colors = new();
            List<int> triangles = new();
            foreach (bool vertical in new[] { false, true })
            {
                foreach (float z in new[] { 0f, 1f })
                {
                    Vector3 cross = vertical ? new Vector3(0f, 0.5f, 0f) : new Vector3(0.5f, 0f, 0f);
                    vertices.Add(-cross + new Vector3(0f, 0f, z));
                    vertices.Add(cross + new Vector3(0f, 0f, z));
                    colors.Add(new Color(z, 0f, 0f, 1f));
                    colors.Add(new Color(z, 0f, 0f, 1f));
                }

                int quad = vertices.Count - 4;
                foreach (int triangle in new[] { 0, 2, 1, 1, 2, 3, 0, 1, 2, 1, 3, 2 })
                    triangles.Add(quad + triangle);
            }

            Mesh mesh = new()
            {
                name = "Secondary pointer validation beam",
                vertices = vertices.ToArray(),
                colors = colors.ToArray(),
                triangles = triangles.ToArray(),
            };
            mesh.RecalculateBounds();
            return mesh;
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

        private static int CountNonZero(Color[] pixels)
        {
            int count = 0;
            foreach (Color pixel in pixels)
            {
                if (pixel.r > 0.003f || pixel.g > 0.003f || pixel.b > 0.003f)
                    count++;
            }

            return count;
        }

        private static int CountBlueLit(Color[] pixels)
        {
            int count = 0;
            foreach (Color pixel in pixels)
            {
                if (pixel.b > 0.15f && pixel.b > pixel.r * 1.5f)
                    count++;
            }

            return count;
        }

        private static float PeakBlue(Color[] pixels)
        {
            float peak = 0f;
            foreach (Color pixel in pixels)
                peak = Mathf.Max(peak, pixel.b);
            return peak;
        }

        private static float MeanLuminance(Color[] pixels)
        {
            float sum = 0f;
            foreach (Color pixel in pixels)
                sum += pixel.r + pixel.g + pixel.b;
            return sum / pixels.Length;
        }

        private static float MaxAlpha(Color[] pixels)
        {
            float peak = 0f;
            foreach (Color pixel in pixels)
                peak = Mathf.Max(peak, pixel.a);
            return peak;
        }

        private static float SampleRegionLuminance(Camera camera, Color[] pixels, Vector3 world, int radius)
        {
            Vector3 viewport = camera.WorldToViewportPoint(world);
            if (viewport.z <= 0f)
                return 0f;
            int cu = Mathf.Clamp(Mathf.RoundToInt(viewport.x * (Resolution - 1)), 0, Resolution - 1);
            int cv = Mathf.Clamp(Mathf.RoundToInt(viewport.y * (Resolution - 1)), 0, Resolution - 1);
            float peak = 0f;
            for (int v = Mathf.Max(0, cv - radius); v <= Mathf.Min(Resolution - 1, cv + radius); v++)
            {
                for (int u = Mathf.Max(0, cu - radius); u <= Mathf.Min(Resolution - 1, cu + radius); u++)
                {
                    Color pixel = pixels[(v * Resolution) + u];
                    peak = Mathf.Max(peak, pixel.r + pixel.g + pixel.b);
                }
            }

            return peak;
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
            using (CommandBuffer commands = new() { name = "Secondary pointer SPI validation" })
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
                float weighted = 0f;
                float total = 0f;
                Color32[] copy = new Color32[pixels.Length];
                for (int index = 0; index < pixels.Length; index++)
                {
                    Color32 pixel = pixels[index];
                    copy[index] = pixel;
                    float blue = pixel.b / 255f;
                    if (pixel.b > 40 && pixel.b > pixel.r * 1.5f)
                        lit++;
                    peak = Mathf.Max(peak, blue);
                    weighted += (index % Resolution) * blue;
                    total += blue;
                }

                stats[eye] = (lit, peak, total > 0.0001f ? weighted / total : 0f);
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

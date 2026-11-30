using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChromaGLS.FerrofluidBundle
{
    internal static class MenuLightCorePatternBakeValidation
    {
        private const BindingFlags Members = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        public static void Run() => FerrofluidValidationRunner.Run(typeof(MenuLightCorePatternBakeValidation));

        private static void RunRuntime()
        {
            Assembly plugin = FerrofluidValidationRuntime.CreateConfig().GetType().Assembly;
            Type pattern = plugin.GetType("ChromaGLS.Settings.MenuLightCorePattern", true);
            Type dataType = plugin.GetType("ChromaGLS.Settings.ParabolicFloorLightMeshData", true);
            Type settingsType = plugin.GetType("ChromaGLS.Settings.ParabolicFloorLightSettings", true);
            object appearance = settingsType.GetField("FloorDefault", Members).GetValue(null);
            appearance = settingsType.GetMethod("WithBrightness", Members).Invoke(appearance, new object[] { 2f });
            Shader bakeShader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/ParabolicFloorReflection.shader");
            bool useBundle = Environment.GetEnvironmentVariable("CHROMAGLS_PATTERN_USE_BUNDLE") == "1";
            Type resourcesType = plugin.GetType("ChromaGLS.Settings.FerrofluidGpuResources", true);
            if (useBundle)
            {
                object[] arguments = { null };
                Check((bool)resourcesType.GetMethod("TryGet", Members).Invoke(null, arguments), "The plugin must load its embedded shader bundle.");
                bakeShader = (Shader)resourcesType.GetProperty("ParabolicFloorReflectionShader", Members).GetValue(arguments[0]);
            }

            Material bake = new(bakeShader);
            Material physical = (Material)plugin.GetType("ChromaGLS.Settings.MenuLightRenderer", true)
                .GetMethod("CreateCoreMaterial", Members).Invoke(null, new[]
                {
                    (object)AssetDatabase.LoadAssetAtPath<Shader>("Assets/Editor/MenuLightCompositionReference.shader"), appearance,
                });
            Mesh core = (Mesh)pattern.GetMethod("CreateMesh", Members).Invoke(null, new[] { Data(dataType, 0f, 1f), (object)"Pattern core fixture" });
            Mesh halo = null;
            RenderTexture destination = new(128, 128, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            RenderTexture frame = new(128, 128, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            GameObject cameraRoot = new("Pattern comparison camera", typeof(Camera));
            GameObject lightRoot = new("Pattern comparison light", typeof(MeshFilter), typeof(MeshRenderer));
            RenderTexture previous = RenderTexture.active;
            bool previousSrgb = GL.sRGBWrite;
            try
            {
                Check(destination.Create() && frame.Create(), "The core-pattern comparison targets must be supported.");
                Camera camera = cameraRoot.GetComponent<Camera>();
                camera.enabled = false;
                camera.orthographic = true;
                camera.orthographicSize = .5f;
                camera.aspect = 1f;
                camera.nearClipPlane = .01f;
                camera.farClipPlane = 5f;
                camera.allowHDR = true;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.clear;
                camera.cullingMask = 1 << 30;
                camera.targetTexture = frame;
                camera.transform.SetPositionAndRotation(new Vector3(.5f, 2f, .5f), Quaternion.Euler(90f, 0f, 0f));
                lightRoot.layer = 30;
                lightRoot.GetComponent<MeshFilter>().sharedMesh = core;
                lightRoot.GetComponent<MeshRenderer>().sharedMaterial = physical;
                // Match the bake's subpixel coverage rather than comparing AA to a single sample.
                Vector2[] offsets = (Vector2[])plugin.GetType("ChromaGLS.Settings.ParabolicFloorReflectionCache", true)
                    .GetField("BakeSampleOffsets", Members).GetValue(null);
                Color[] actualPhysical = new Color[128 * 128];
                foreach (Vector2 offset in offsets)
                {
                    camera.transform.position = new Vector3(.5f - (offset.x / 128f), 2f, .5f - (offset.y / 128f));
                    camera.Render();
                    Color[] sample = FerrofluidValidationRuntime.Read(frame);
                    for (int index = 0; index < sample.Length; index++)
                        actualPhysical[index] += sample[index] / offsets.Length;
                }

                Bake();
                Color[] actualBaked = FerrofluidValidationRuntime.Read(destination);
                Color radiance = (Color)settingsType.GetMethod("EvaluateColor", Members).Invoke(appearance, null);
                float bloomMultiplier = (float)settingsType.GetMethod("EvaluateBloomMultiplier", Members).Invoke(appearance, null);
                // Unity converts Color properties to linear before supplying the shader uniform.
                Color shaderRadiance = QualitySettings.activeColorSpace == ColorSpace.Linear ? radiance.linear : radiance;
                float rgbScale = Mathf.Max(shaderRadiance.r, Mathf.Max(shaderRadiance.g, shaderRadiance.b)) * radiance.a;
                float alphaScale = radiance.a * bloomMultiplier;
                Check(rgbScale > 1f && alphaScale > 0f, "The pattern comparison must exercise HDR radiance and a nonzero native bloom payload.");
                Debug.Log($"[MenuLightCorePatternBakeValidation] colorSpace={QualitySettings.activeColorSpace} shaderRadiance={shaderRadiance:F6} rgbScale={rgbScale:R} alphaScale={alphaScale:R}");
                CompareLookup(destination, actualPhysical, rgbScale);
                SaveAlpha("physical-alpha.png", actualPhysical, alphaScale);
                SaveAlpha("baked-alpha.png", actualBaked, alphaScale);
                float maximumError = 0f;
                float minimumMask = 1f;
                float maximumMask = 0f;
                for (int y = 4; y < 124; y++)
                {
                    for (int x = 4; x < 124; x++)
                    {
                        int index = y * 128 + x;
                        Color a = actualPhysical[index];
                        Color b = actualBaked[index];
                        for (int channel = 0; channel < 3; channel++)
                            maximumError = Mathf.Max(maximumError, Mathf.Abs(a[channel] - b[channel]) / rgbScale);

                        maximumError = Mathf.Max(maximumError, Mathf.Abs(a.a - b.a) / alphaScale);
                        minimumMask = Mathf.Min(minimumMask, b.a / alphaScale);
                        maximumMask = Mathf.Max(maximumMask, b.a / alphaScale);
                    }
                }

                Debug.Log($"[MenuLightCorePatternBakeValidation] source={(useBundle ? "embedded" : "shader")} maximumNormalizedDifference={maximumError:R} bakedMaskMinimum={minimumMask:R} maximum={maximumMask:R}");
                Check(minimumMask < .97f && maximumMask - minimumMask > .03f, "The saved reflection core must contain the circle pattern.");
                Check(maximumError < .025f, "The physical core and baked core must preserve the same pattern phase, scale, HDR radiance and native alpha within subpixel-AA tolerance.");

                Object.DestroyImmediate(core);
                core = (Mesh)pattern.GetMethod("CreateMesh", Members).Invoke(null, new[] { Data(dataType, 0f, .4f), (object)"Pattern core left" });
                halo = new Mesh
                {
                    vertices = new[] { Vector3.zero, Vector3.right, Vector3.right + Vector3.forward, Vector3.forward },
                    triangles = new[] { 0, 2, 1, 0, 3, 2 },
                    colors = new[] { Color.white, Color.white, Color.white, Color.white },
                    uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up },
                };
                Bake();
                Color[] withHalo = FerrofluidValidationRuntime.Read(destination);
                Color glow = (Color)settingsType.GetMethod("EvaluateGlowColor", Members).Invoke(appearance, null);
                Color expectedGlow = new(glow.r * glow.a, glow.g * glow.a, glow.b * glow.a, 0f);
                float glowScale = Mathf.Max(expectedGlow.r, Mathf.Max(expectedGlow.g, expectedGlow.b));
                Check(glowScale > .001f, "The halo fixture must emit measurable radiance.");
                float maximumHaloError = 0f;
                for (int y = 4; y < 124; y++)
                {
                    for (int x = 80; x < 124; x++)
                    {
                        Color actual = withHalo[y * 128 + x];
                        for (int channel = 0; channel < 3; channel++)
                            maximumHaloError = Mathf.Max(maximumHaloError, Mathf.Abs(actual[channel] - expectedGlow[channel]) / glowScale);

                        Check(Mathf.Abs(actual.a) < .001f, "The planar halo must not inherit the core's native bloom alpha.");
                    }
                }

                Debug.Log($"[MenuLightCorePatternBakeValidation] maximumNormalizedHaloError={maximumHaloError:R}");
                Check(maximumHaloError < .002f, "The saved reflection halo must stay spatially uniform and unpatterned.");
                Debug.Log("[MenuLightCorePatternBakeValidation] PASS: core pattern agrees with the visible-light reference; HDR and alpha survive; halo stays unpatterned.");

                // The production ribbon path bakes an unfolded surface net through
                // BakeWithPattern: build a capped ribbon, draw its reflection top with the
                // generated per-light atlas, and compare it to the baked slice.
                object[] ribbon = BuildRibbon(plugin, .18375f, .2f);
                object netLayout = ribbon[0];
                Mesh netMesh = (Mesh)pattern.GetMethod("CreateMesh", Members).Invoke(null, new[] { ribbon[1], (object)"Pattern net core" });
                Texture netAtlas = (Texture)netLayout.GetType().GetMethod("CreateTexture", Members).Invoke(netLayout, null);
                try
                {
                    Bounds netBounds = netMesh.bounds;
                    Vector4 netBoundsVector = new(netBounds.min.x, netBounds.min.z, 1f / netBounds.size.x, 1f / netBounds.size.z);
                    physical.mainTexture = netAtlas;
                    lightRoot.GetComponent<MeshFilter>().sharedMesh = netMesh;
                    camera.aspect = netBounds.size.x / netBounds.size.z;
                    camera.orthographicSize = netBounds.size.z / 2f;
                    Vector3 netCenter = new(netBounds.center.x, 2f, netBounds.center.z);
                    float worldPerPixelX = netBounds.size.x / 128f;
                    float worldPerPixelZ = netBounds.size.z / 128f;
                    Color[] netPhysical = new Color[128 * 128];
                    foreach (Vector2 offset in offsets)
                    {
                        camera.transform.position = netCenter + new Vector3(-offset.x * worldPerPixelX, 0f, -offset.y * worldPerPixelZ);
                        camera.Render();
                        Color[] sample = FerrofluidValidationRuntime.Read(frame);
                        for (int index = 0; index < sample.Length; index++)
                            netPhysical[index] += sample[index] / offsets.Length;
                    }

                    Action<RenderTexture, RenderTexture> netCopy = (source, target) => Graphics.Blit(source, target);
                    plugin.GetType("ChromaGLS.Settings.ParabolicFloorReflectionCache", true)
                        .GetMethod("BakeWithPattern", Members).Invoke(null, new object[]
                        {
                            bake, netMesh, null, appearance, netBoundsVector, destination, netCopy, netAtlas,
                        });
                    Color[] netBaked = FerrofluidValidationRuntime.Read(destination);
                    SaveAlpha("net-physical-alpha.png", netPhysical, alphaScale);
                    SaveAlpha("net-baked-alpha.png", netBaked, alphaScale);
                    float netError = 0f;
                    float netMin = 1f;
                    float netMax = 0f;
                    for (int y = 4; y < 124; y++)
                    {
                        for (int x = 4; x < 124; x++)
                        {
                            int index = (y * 128) + x;
                            Color a = netPhysical[index];
                            Color b = netBaked[index];
                            for (int channel = 0; channel < 3; channel++)
                                netError = Mathf.Max(netError, Mathf.Abs(a[channel] - b[channel]) / rgbScale);

                            netError = Mathf.Max(netError, Mathf.Abs(a.a - b.a) / alphaScale);
                            netMin = Mathf.Min(netMin, b.a / alphaScale);
                            netMax = Mathf.Max(netMax, b.a / alphaScale);
                        }
                    }

                    Debug.Log($"[MenuLightCorePatternBakeValidation] netAtlas={netAtlas.width}x{netAtlas.height} maximumNormalizedDifference={netError:R} bakedMaskMinimum={netMin:R} maximum={netMax:R}");
                    Check(netMin < .97f && netMax - netMin > .03f, "The baked surface net must contain the circle pattern.");
                    Check(netError < .025f, "The generated surface atlas must bake the same pattern the visible core renders.");
                    Debug.Log("[MenuLightCorePatternBakeValidation] PASS: the unfolded net atlas binds through BakeWithPattern identically to the visible core.");
                }
                finally
                {
                    Object.DestroyImmediate(netMesh);
                    Object.DestroyImmediate(netAtlas);
                }

                void Bake()
                {
                    Action<RenderTexture, RenderTexture> copy = (source, target) => Graphics.Blit(source, target);
                    plugin.GetType("ChromaGLS.Settings.ParabolicFloorReflectionCache", true)
                        .GetMethod("Bake", Members).Invoke(null, new object[]
                        {
                            bake, core, halo, appearance, new Vector4(0f, 0f, 1f, 1f), destination, copy,
                        });
                }
            }
            finally
            {
                RenderTexture.active = previous;
                GL.sRGBWrite = previousSrgb;
                Object.DestroyImmediate(cameraRoot);
                Object.DestroyImmediate(lightRoot);
                Object.DestroyImmediate(core);
                if (halo != null)
                    Object.DestroyImmediate(halo);

                Object.DestroyImmediate(physical);
                Object.DestroyImmediate(bake);
                destination.Release();
                frame.Release();
                Object.DestroyImmediate(destination);
                Object.DestroyImmediate(frame);
                pattern.GetMethod("Release", Members).Invoke(null, null);
                if (useBundle)
                    resourcesType.GetMethod("EndMenuSession", Members).Invoke(null, null);
            }
        }

        private static void CompareLookup(RenderTexture baked, Color[] physical, float rgbScale)
        {
            Type globalsType = typeof(MenuLightReflectionValidation).GetNestedType("SavedGlobals", BindingFlags.NonPublic);
            using IDisposable saved = (IDisposable)Activator.CreateInstance(globalsType, true);
            RenderTexture array = new(128, 128, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear)
            {
                dimension = UnityEngine.Rendering.TextureDimension.Tex2DArray,
                volumeDepth = 1,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            Material surface = new(AssetDatabase.LoadAssetAtPath<Shader>("Assets/FerrofluidSurface.shader"));
            try
            {
                Check(array.Create(), "The spatial lookup diagnostic target must be available.");
                Graphics.CopyTexture(baked, 0, 0, array, 0, 0);
                Matrix4x4[] matrices = new Matrix4x4[8];
                Vector4[] bounds = new Vector4[8];
                Vector4[] flags = new Vector4[8];
                matrices[0] = Matrix4x4.identity;
                bounds[0] = new Vector4(0f, 0f, 1f, 1f);
                flags[0] = new Vector4(1f, 0f, 0f, 0f);
                Shader.SetGlobalMatrixArray("_FerrofluidMenuLightWorldToLocal", matrices);
                Shader.SetGlobalVectorArray("_FerrofluidMenuLightBounds", bounds);
                Shader.SetGlobalVectorArray("_FerrofluidMenuLightFlags", flags);
                Shader.SetGlobalFloat("_FerrofluidMenuLightCount", 1f);
                Shader.SetGlobalTexture("_FerrofluidMenuLightReflections", array);
                surface.EnableKeyword("FERROFLUID_NO_REFLECTIONS");
                surface.DisableKeyword("FERROFLUID_ROOM_REFLECTIONS");
                surface.SetVector("_FerrofluidReflectionStrengths", new Vector4(0f, 0f, 1f, 1f));
                surface.SetFloat("_ValidationOutput", 4f);
                float maximumError = 0f;
                foreach (int y in new[] { 16, 48, 80, 112 })
                {
                    foreach (int x in new[] { 16, 48, 80, 112 })
                    {
                        Vector3 origin = new((x + .5f) / 128f, 1f, (y + .5f) / 128f);
                        surface.SetVector("_ValidationWorldPosition", origin);
                        surface.SetVector("_ValidationCameraPosition", origin + Vector3.up);
                        Color[] pixels = FerrofluidShadingValidation.Capture(surface, Vector3.back, Vector3.back, 0f, 0f, "core-bake-lookup", 8, false);
                        Color sampled = pixels[pixels.Length / 2];
                        for (int channel = 0; channel < 3; channel++)
                            maximumError = Mathf.Max(maximumError, Mathf.Abs(sampled[channel] - physical[y * 128 + x][channel]) / rgbScale);
                    }
                }

                Debug.Log($"[MenuLightCorePatternBakeValidation] maximumNormalizedReflectionLookupDifference={maximumError:R}");
                Check(maximumError < .025f, "The production reflection lookup must preserve the visible core pattern at matching world positions.");
            }
            finally
            {
                array.Release();
                Object.DestroyImmediate(array);
                Object.DestroyImmediate(surface);
            }
        }

        private static void SaveAlpha(string name, Color[] pixels, float scale)
        {
            string directory = Environment.GetEnvironmentVariable("CHROMAGLS_PATTERN_ARTIFACTS");
            if (string.IsNullOrEmpty(directory))
                return;

            Directory.CreateDirectory(directory);
            Texture2D image = new(128, 128, TextureFormat.RGBA32, false, true);
            try
            {
                Color[] display = new Color[pixels.Length];
                for (int index = 0; index < display.Length; index++)
                {
                    float alpha = pixels[index].a / scale;
                    display[index] = new Color(alpha, alpha, alpha, 1f);
                }

                image.SetPixels(display);
                image.Apply();
                File.WriteAllBytes(Path.Combine(directory, name), image.EncodeToPNG());
            }
            finally
            {
                Object.DestroyImmediate(image);
            }
        }

        private static object[] BuildRibbon(Assembly plugin, float width, float depth)
        {
            Type geometry = plugin.GetType("ChromaGLS.Settings.MenuLightGeometry", true);
            Vector3[] positive = { new(-.6f, 0f, -width * .5f), new(.6f, 0f, -width * .5f) };
            Vector3[] negative = { new(-.6f, 0f, width * .5f), new(.6f, 0f, width * .5f) };
            object core = geometry.GetMethod("CreateRibbon", Members).Invoke(
                null, new object[] { positive, negative, depth, null, true });
            object reflection = geometry.GetMethod("TopSurface", Members).Invoke(null, new[] { core });
            return new[]
            {
                reflection.GetType().GetField("SurfaceLayout", Members).GetValue(reflection),
                reflection,
            };
        }

        private static object Data(Type dataType, float minimumX, float maximumX)
            => Activator.CreateInstance(
                dataType,
                Members,
                null,
                new object[]
                {
                    new[] { new Vector3(minimumX, 0f, 0f), new Vector3(maximumX, 0f, 0f), new Vector3(maximumX, 0f, 1f), new Vector3(minimumX, 0f, 1f) },
                    new[] { 0, 2, 1, 0, 3, 2 },
                    new[] { Color.white, Color.white, Color.white, Color.white },
                    new Vector2[4],
                    new[]
                    {
                        new Vector2(minimumX, 0f),
                        new Vector2(maximumX, 0f),
                        new Vector2(maximumX, 1f),
                        new Vector2(minimumX, 1f),
                    },
                },
                null);

        private static void Check(bool condition, string message)
        {
            if (!condition)
                throw new Exception(message);
        }
    }
}

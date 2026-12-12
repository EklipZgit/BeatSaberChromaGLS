using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChromaGLS.FerrofluidBundle
{
    internal static class FerrofluidRoomStateGroundValidation
    {
        private static readonly Vector3 CapturePosition = new(0f, 1.7f, -0.6096f);
        private static readonly Color Ground = new(0.02f, 0.04f, 0.06f, 1f);
        private static readonly Color Horizon = new(0.02f, 0.04f, 0.46f, 1f);
        private static readonly Vector3[] Forward = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        private static readonly Vector3[] Up = { Vector3.up, Vector3.up, Vector3.back, Vector3.forward, Vector3.up, Vector3.up };

        public static void Run() => FerrofluidValidationRunner.Run(typeof(FerrofluidRoomStateGroundValidation));

        private static void RunRuntime()
        {
            string[] textureNames = { "_FerrofluidRoomEnvironment", "_FerrofluidFloorReflection" };
            string[] vectorNames =
            {
                "_FerrofluidRoomCapturePosition", "_FerrofluidRoomLogoPlane", "_FerrofluidFloorReflectionBounds",
            };
            string[] floatNames = { "_FerrofluidRoomFloorY", "_FerrofluidFloorReflectionY", "_FerrofluidMenuLightCount", "_FerrofluidParabolaReflectionEnabled" };
            Texture[] oldTextures = Array.ConvertAll(textureNames, Shader.GetGlobalTexture);
            Vector4[] oldVectors = Array.ConvertAll(vectorNames, Shader.GetGlobalVector);
            float[] oldFloats = Array.ConvertAll(floatNames, Shader.GetGlobalFloat);
            bool oldRoom = Shader.IsKeywordEnabled("FERROFLUID_ROOM_REFLECTIONS");
            bool oldNone = Shader.IsKeywordEnabled("FERROFLUID_NO_REFLECTIONS");
            List<Object> owned = new();
            List<string> failures = new();
            try
            {
                Shader.EnableKeyword("FERROFLUID_ROOM_REFLECTIONS");
                Shader.DisableKeyword("FERROFLUID_NO_REFLECTIONS");
                Shader.SetGlobalFloat("_FerrofluidMenuLightCount", 0f);
                Shader.SetGlobalFloat("_FerrofluidParabolaReflectionEnabled", 0f);
                Shader.SetGlobalFloat("_FerrofluidFloorReflectionY", 0.005f);
                Shader.SetGlobalVector("_FerrofluidFloorReflectionBounds", new Vector4(-2f, -2f, 0.25f, 0.25f));
                Shader.SetGlobalVector("_FerrofluidRoomCapturePosition", CapturePosition);
                Shader.SetGlobalFloat("_FerrofluidRoomFloorY", 0f);
                Shader.SetGlobalVector("_FerrofluidRoomLogoPlane", new Vector4(0f, 0f, 1f, -26.1f));
                Shader.SetGlobalTexture("_FerrofluidFloorReflection", Texture2D.blackTexture);

                Material material = new(AssetDatabase.LoadAssetAtPath<Shader>("Assets/FerrofluidSurface.shader"));
                owned.Add(material);
                material.SetFloat("_ValidationOutput", 4f);
                material.SetVector("_FerrofluidReflectionStrengths", new Vector4(1f, 1f, 0f, 1f));
                Cubemap environment = MakeEnvironment();
                owned.Add(environment);
                Shader.SetGlobalTexture("_FerrofluidRoomEnvironment", environment);

                foreach (int shape in new[] { 1, 2 })
                {
                    material.SetFloat("_SurfaceShapeMode", shape);
                    // The horizon band lives in the cubemap: an unobstructed near-horizontal
                    // ray reads it directly, while a ray grazing the floor far away still
                    // reprojects onto the band at the horizon line.
                    CheckColor("baked-horizon-above-floor",
                        Sample("baked-horizon-above-floor", new Vector3(0f, 0.5f, 0f), new Vector3(0f, 0.04f, 8f)),
                        Horizon);
                    CheckColor("far-floor-keeps-horizon-line",
                        Sample("far-floor-keeps-horizon-line", new Vector3(0f, 0.5f, 0f), new Vector3(0f, -0.005f, 8f)),
                        Horizon);
                    CheckColor("low-viewpoint-ground-only",
                        Sample("low-viewpoint-ground-only", new Vector3(0f, 0.25f, 0f), new Vector3(0f, -0.5f, 8f)),
                        Ground);
                    Color nearFloor = Sample("near-ground-without-far-neon", new Vector3(0f, 0.5f, 0f), new Vector3(0f, -0.5f, 1f));
                    CheckColor("near-ground-retains-dim-room", nearFloor, Ground);

                    Texture2D feet = new(2, 2, TextureFormat.RGBAFloat, false, true);
                    feet.SetPixels(new[] { new Color(2f, 3f, 4f), new Color(2f, 3f, 4f), new Color(2f, 3f, 4f), new Color(2f, 3f, 4f) });
                    feet.Apply();
                    owned.Add(feet);
                    Shader.SetGlobalTexture("_FerrofluidFloorReflection", feet);
                    Vector3 capturedPoint = new(-0.06290107f, 0.10990341f, -0.368469864f);
                    Vector3 capturedRay = new(-0.1218364436f, -0.3576117777f, 0.9258885989f);
                    CheckColor("captured-feet-without-distant-light", Sample("captured-feet", capturedPoint, capturedRay),
                        new Color(2f + Ground.r, 3f + Ground.g, 4f + Ground.b));
                    material.SetVector("_FerrofluidReflectionStrengths", new Vector4(0f, 1f, 0f, 1f));
                    CheckColor("room-slider-preserves-feet", Sample("room-zero", capturedPoint, capturedRay), new Color(2f, 3f, 4f));
                    material.SetVector("_FerrofluidReflectionStrengths", new Vector4(1f, 1f, 0f, 1f));
                    Shader.SetGlobalTexture("_FerrofluidFloorReflection", Texture2D.blackTexture);
                    CheckColor("elevated-sign-still-visible-before-floor",
                        Sample("elevated-sign", new Vector3(0f, 20f, 0f), new Vector3(0f, -4f, 26.1f)),
                        new Color(10f + Ground.r, Ground.g, Ground.b));

                    // The floor shadow mask dims only captured floor content near the body:
                    // a uniform white mask with floor 0 and strength .85 attenuates by 85
                    // percent wherever the reflection ray hits inside the mask footprint at
                    // any fragment height; every other case keeps factor 1.
                    Color feetColor = new(2f, 3f, 4f, 1f);
                    Vector3 groundDown = new(0f, -1f, 0f);
                    Shader.SetGlobalTexture("_FerrofluidFloorReflection", feet);
                    Shader.SetGlobalFloat("_FerrofluidFloorReflectionY", -1f);
                    material.SetTexture("_FerrofluidReflectionShadowMask", Texture2D.whiteTexture);
                    material.SetVector("_FerrofluidReflectionShadowBounds", new Vector4(-2f, -2f, 0.25f, 0.25f));
                    material.SetVector("_FerrofluidReflectionShadowParameters", new Vector4(0f, 0f, 0.85f, 1f));
                    material.SetVector("_FerrofluidReflectionStrengths", new Vector4(0f, 1f, 0f, 1f));
                    CheckColor("shadow-contact-at-ground",
                        Sample("shadow-contact-at-ground", new Vector3(0f, 0.001f, 0f), groundDown),
                        feetColor * 0.1500104f);
                    CheckColor("shadow-mid-height",
                        Sample("shadow-mid-height", new Vector3(0f, 0.25f, 0f), groundDown),
                        feetColor * 0.15f);
                    CheckColor("shadow-half-height",
                        Sample("shadow-half-height", new Vector3(0f, 0.5f, 0f), groundDown),
                        feetColor * 0.15f);
                    CheckColor("shadow-high-inside-mask",
                        Sample("shadow-high-inside-mask", new Vector3(0f, 0.9f, 0f), groundDown),
                        feetColor * 0.15f);
                    // The feet patch shares the mask's [-2,2] footprint, so shrink the mask
                    // to [-0.5,0.5]: the oblique ray lands at z=0.6 on the floor plane
                    // (outside the mask) and z=1.8 on the feet patch (inside its bounds),
                    // proving the shadow ends at the mask footprint, not by height.
                    material.SetVector("_FerrofluidReflectionShadowBounds", new Vector4(-0.5f, -0.5f, 1f, 1f));
                    CheckColor("shadow-oblique-outside-mask",
                        Sample("shadow-oblique-outside-mask", new Vector3(0f, 0.5f, 0f), new Vector3(0f, -1f, 1.2f)),
                        feetColor);
                    material.SetVector("_FerrofluidReflectionShadowBounds", new Vector4(-2f, -2f, 0.25f, 0.25f));
                    material.SetTexture("_FerrofluidReflectionShadowMask", Texture2D.blackTexture);
                    CheckColor("shadow-empty-mask",
                        Sample("shadow-empty-mask", new Vector3(0f, 0.001f, 0f), groundDown),
                        feetColor);
                    material.SetTexture("_FerrofluidReflectionShadowMask", Texture2D.whiteTexture);
                    material.SetVector("_FerrofluidReflectionShadowBounds", new Vector4(10f, 10f, 0.25f, 0.25f));
                    CheckColor("shadow-outside-bounds",
                        Sample("shadow-outside-bounds", new Vector3(0f, 0.001f, 0f), groundDown),
                        feetColor);
                    material.SetVector("_FerrofluidReflectionShadowBounds", new Vector4(-2f, -2f, 0.25f, 0.25f));
                    material.SetVector("_FerrofluidReflectionShadowParameters", new Vector4(0f, 0f, 0.85f, 0f));
                    CheckColor("shadow-disabled",
                        Sample("shadow-disabled", new Vector3(0f, 0.001f, 0f), groundDown),
                        feetColor);
                    material.SetVector("_FerrofluidReflectionShadowParameters", new Vector4(0f, 0f, 0.85f, 1f));
                    material.SetVector("_FerrofluidReflectionStrengths", new Vector4(1f, 0f, 0f, 1f));
                    CheckColor("shadow-upward-untouched",
                        Sample("shadow-upward", new Vector3(0f, 0.25f, 0f), new Vector3(0f, 1f, 0f)),
                        new Color(10f + Ground.r, Ground.g, Ground.b));
                    CheckColor("shadow-nearer-sign-untouched",
                        Sample("shadow-nearer-sign", new Vector3(0f, 0.25f, 0f), new Vector3(0f, -0.005f, 1f)),
                        Horizon);
                    // The same factor dims the cubemap floor region itself when the ray
                    // reaches the ground unobstructed by the nearer sign plane.
                    material.SetVector("_FerrofluidReflectionStrengths", new Vector4(1f, 0f, 0f, 1f));
                    CheckColor("shadow-room-floor-contact",
                        Sample("shadow-room-floor-contact", new Vector3(0f, 0.001f, 0f), groundDown),
                        Ground * 0.1500104f);
                    CheckColor("shadow-room-floor-mid-height",
                        Sample("shadow-room-floor-mid-height", new Vector3(0f, 0.25f, 0f), groundDown),
                        Ground * 0.15f);
                    CheckColor("shadow-room-floor-half-height",
                        Sample("shadow-room-floor-half-height", new Vector3(0f, 0.5f, 0f), groundDown),
                        Ground * 0.15f);
                    CheckColor("shadow-room-floor-high-inside-mask",
                        Sample("shadow-room-floor-high-inside-mask", new Vector3(0f, 0.9f, 0f), groundDown),
                        Ground * 0.15f);
                    CheckColor("shadow-room-floor-oblique-outside-mask",
                        Sample("shadow-room-floor-oblique-outside-mask", new Vector3(0f, 0.5f, 0f), new Vector3(0f, -0.1f, 1f)),
                        Ground);
                    material.SetVector("_FerrofluidReflectionStrengths", new Vector4(1f, 1f, 0f, 1f));
                    Shader.SetGlobalTexture("_FerrofluidFloorReflection", Texture2D.blackTexture);
                    Shader.SetGlobalFloat("_FerrofluidFloorReflectionY", 0.005f);

                    // The menu-light contribution lands after the floor attenuation and
                    // must be identical under the full mask and with dimming disabled.
                    RenderTexture lightArray = new(4, 4, 0, RenderTextureFormat.RGB111110Float, RenderTextureReadWrite.Linear)
                    {
                        dimension = UnityEngine.Rendering.TextureDimension.Tex2DArray,
                        volumeDepth = 1,
                        useMipMap = true,
                        autoGenerateMips = false,
                    };
                    owned.Add(lightArray);
                    Texture previousLightArray = Shader.GetGlobalTexture("_FerrofluidMenuLightReflections");
                    Matrix4x4[] previousMatrices = Shader.GetGlobalMatrixArray("_FerrofluidMenuLightWorldToLocal");
                    Vector4[] previousLightBounds = Shader.GetGlobalVectorArray("_FerrofluidMenuLightBounds");
                    Vector4[] previousLightFlags = Shader.GetGlobalVectorArray("_FerrofluidMenuLightFlags");
                    try
                    {
                        Require(lightArray.Create(), "the menu-light marker array must allocate.");
                        Graphics.SetRenderTarget(lightArray, 0, CubemapFace.Unknown, 0);
                        GL.Clear(false, true, new Color(2f, 0.25f, 0.125f, 1f));
                        lightArray.GenerateMips();
                        Matrix4x4[] lightMatrices = new Matrix4x4[8];
                        Vector4[] lightBounds = new Vector4[8];
                        Vector4[] lightFlags = new Vector4[8];
                        lightMatrices[0] = Matrix4x4.identity;
                        lightBounds[0] = new Vector4(-2f, -2f, 0.25f, 0.25f);
                        lightFlags[0] = new Vector4(1f, 0f, 0f, 0f);
                        Shader.SetGlobalTexture("_FerrofluidMenuLightReflections", lightArray);
                        Shader.SetGlobalFloat("_FerrofluidMenuLightCount", 1f);
                        Shader.SetGlobalMatrixArray("_FerrofluidMenuLightWorldToLocal", lightMatrices);
                        Shader.SetGlobalVectorArray("_FerrofluidMenuLightBounds", lightBounds);
                        Shader.SetGlobalVectorArray("_FerrofluidMenuLightFlags", lightFlags);
                        Color marker = new(2f, 0.25f, 0.125f);
                        material.SetVector("_FerrofluidReflectionStrengths", new Vector4(0f, 0f, 1f, 1f));
                        CheckColor("menu-light-under-mask",
                            Sample("menu-light-under-mask", new Vector3(0f, 0.25f, 0f), groundDown),
                            marker);
                        material.SetVector("_FerrofluidReflectionShadowParameters", new Vector4(0f, 0f, 0.85f, 0f));
                        CheckColor("menu-light-unmasked",
                            Sample("menu-light-unmasked", new Vector3(0f, 0.25f, 0f), groundDown),
                            marker);
                        material.SetVector("_FerrofluidReflectionShadowParameters", new Vector4(0f, 0f, 0.85f, 1f));
                        Shader.SetGlobalTexture("_FerrofluidFloorReflection", feet);
                        Shader.SetGlobalFloat("_FerrofluidFloorReflectionY", -1f);
                        material.SetVector("_FerrofluidReflectionStrengths", new Vector4(0f, 1f, 1f, 1f));
                        CheckColor("shadow-floor-dims-beside-light",
                            Sample("shadow-floor-dims-beside-light", new Vector3(0f, 0.25f, 0f), groundDown),
                            marker + (feetColor * 0.15f));
                        material.SetVector("_FerrofluidReflectionStrengths", new Vector4(1f, 1f, 0f, 1f));
                    }
                    finally
                    {
                        Shader.SetGlobalTexture("_FerrofluidMenuLightReflections", previousLightArray);
                        Shader.SetGlobalFloat("_FerrofluidMenuLightCount", 0f);
                        Shader.SetGlobalMatrixArray("_FerrofluidMenuLightWorldToLocal", previousMatrices ?? new Matrix4x4[8]);
                        Shader.SetGlobalVectorArray("_FerrofluidMenuLightBounds", previousLightBounds ?? new Vector4[8]);
                        Shader.SetGlobalVectorArray("_FerrofluidMenuLightFlags", previousLightFlags ?? new Vector4[8]);
                        material.SetVector("_FerrofluidReflectionShadowParameters", Vector4.zero);
                        material.SetTexture("_FerrofluidReflectionShadowMask", null);
                        material.SetVector("_FerrofluidReflectionStrengths", new Vector4(1f, 1f, 0f, 1f));
                        Shader.SetGlobalTexture("_FerrofluidFloorReflection", Texture2D.blackTexture);
                        Shader.SetGlobalFloat("_FerrofluidFloorReflectionY", 0.005f);
                    }
                }

                foreach (string tier in new[] { "Low", "High" })
                {
                    string prefix = tier == "High" ? "room-reflections-high-" : "room-reflections-";
                    Cubemap on = AssetDatabase.LoadAssetAtPath<Cubemap>("Assets/Generated/" + prefix + "on.cubemap");
                    Cubemap off = AssetDatabase.LoadAssetAtPath<Cubemap>("Assets/Generated/" + prefix + "off.cubemap");
                    if (on == null || off == null)
                        throw new Exception("Both actual " + tier + " full-scene maps are required.");
                    Vector3 blueTarget = new(5f, 14.82f, 26.09f);
                    Shader.SetGlobalTexture("_FerrofluidRoomEnvironment", on);
                    Color blueOn = Sample(tier + "-saber-on", CapturePosition, blueTarget - CapturePosition);
                    Shader.SetGlobalTexture("_FerrofluidRoomEnvironment", off);
                    Color blueOff = Sample(tier + "-saber-off", CapturePosition, blueTarget - CapturePosition);
                    Require(blueOn.b > 0.5f && blueOff.b > 0.5f && blueOff.b >= 0.85f * blueOn.b,
                        tier + " must preserve the non-flickering SABER light/bloom when E turns off: " + blueOn + " -> " + blueOff);
                }

                if (failures.Count > 0)
                    throw new Exception("Room state/ground assertions: " + string.Join(" | ", failures));
                Debug.Log("[FerrofluidRoomStateGroundValidation] PASS: both E states, baked horizon above and at the floor line, near-floor occlusion and room strength.");

                Color Sample(string name, Vector3 origin, Vector3 ray)
                {
                    ray.Normalize();
                    material.SetVector("_ValidationWorldPosition", origin);
                    material.SetVector("_ValidationCameraPosition", origin + ray);
                    Color[] pixels = FerrofluidShadingValidation.Capture(material, ray, ray, 0f, 0f, name, 8, false);
                    Color actual = pixels[pixels.Length / 2];
                    for (int channel = 0; channel < 3; channel++)
                        Require(!float.IsNaN(actual[channel]) && !float.IsInfinity(actual[channel]), name + " produced non-finite radiance.");
                    Debug.Log("[FerrofluidRoomStateGroundValidation] " + name + " shape=" + material.GetFloat("_SurfaceShapeMode") + " actual=" + actual.ToString("F6"));
                    return actual;
                }

                void Require(bool condition, string message)
                {
                    if (!condition)
                        failures.Add(message);
                }

                void CheckColor(string name, Color actual, Color expected)
                {
                    for (int channel = 0; channel < 3; channel++)
                        Require(Mathf.Abs(actual[channel] - expected[channel]) < 0.01f, name + ": " + actual + " != " + expected);
                }
            }
            finally
            {
                for (int index = 0; index < textureNames.Length; index++)
                    Shader.SetGlobalTexture(textureNames[index], oldTextures[index]);
                for (int index = 0; index < vectorNames.Length; index++)
                    Shader.SetGlobalVector(vectorNames[index], oldVectors[index]);
                for (int index = 0; index < floatNames.Length; index++)
                    Shader.SetGlobalFloat(floatNames[index], oldFloats[index]);
                if (oldRoom)
                    Shader.EnableKeyword("FERROFLUID_ROOM_REFLECTIONS");
                else
                    Shader.DisableKeyword("FERROFLUID_ROOM_REFLECTIONS");
                if (oldNone)
                    Shader.EnableKeyword("FERROFLUID_NO_REFLECTIONS");
                else
                    Shader.DisableKeyword("FERROFLUID_NO_REFLECTIONS");
                RenderTexture.active = null;
                foreach (Object instance in owned)
                    Object.DestroyImmediate(instance);
            }
        }

        private static Cubemap MakeEnvironment()
        {
            const int Size = 64;
            Cubemap cube = new(Size, TextureFormat.RGBAFloat, false) { filterMode = FilterMode.Bilinear };
            for (int face = 0; face < 6; face++)
            {
                Color[] pixels = new Color[Size * Size];
                for (int y = 0; y < Size; y++)
                {
                    for (int x = 0; x < Size; x++)
                    {
                        Vector3 direction = (Forward[face]
                            + Vector3.Cross(Up[face], Forward[face]) * (2f * (x + 0.5f) / Size - 1f)
                            - Up[face] * (2f * (y + 0.5f) / Size - 1f)).normalized;
                        // The horizon band is baked into the map; the sign hotspot stays above it.
                        pixels[y * Size + x] = Ground
                            + (Mathf.Abs(direction.y) < 0.08f ? new Color(0f, 0f, 0.4f, 0f) : Color.black)
                            + (direction.y > 0.15f ? new Color(10f, 0f, 0f, 0f) : Color.black);
                    }
                }
                cube.SetPixels(pixels, (CubemapFace)face);
            }
            cube.Apply(false);
            return cube;
        }
    }
}

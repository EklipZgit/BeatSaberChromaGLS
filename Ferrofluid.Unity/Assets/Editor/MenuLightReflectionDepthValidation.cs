using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ChromaGLS.FerrofluidBundle
{
    // Compare the two production lookups with position-encoded markers, not uniform colours.
    internal static class MenuLightReflectionDepthValidation
    {
        public static void Run() => FerrofluidValidationRunner.Run(typeof(MenuLightReflectionDepthValidation));

        private static void RunRuntime()
        {
            Type globalsType = typeof(MenuLightReflectionValidation).GetNestedType("SavedGlobals", BindingFlags.NonPublic);
            using IDisposable saved = (IDisposable)Activator.CreateInstance(globalsType, true);
            RenderTexture previous = RenderTexture.active;
            bool previousSrgb = GL.sRGBWrite;
            bool split = Shader.IsKeywordEnabled("FERROFLUID_SPLIT_MENU_LIGHT_REFLECTIONS");
            Texture2D feet = new(128, 128, TextureFormat.RGBAFloat, false, true)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            Texture2D light = new(128, 128, TextureFormat.RGBAFloat, false, true)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            RenderTexture array = new(128, 128, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear)
            {
                dimension = TextureDimension.Tex2DArray,
                volumeDepth = 1,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            Cubemap room = new(4, TextureFormat.RGBAFloat, false);
            Material material = new(AssetDatabase.LoadAssetAtPath<Shader>("Assets/FerrofluidSurface.shader"));
            try
            {
                Check(array.Create(), "The depth-comparison marker array must be supported.");
                Matrix4x4 localToWorld = Matrix4x4.TRS(new Vector3(.4f, 0f, -.35f), Quaternion.Euler(0f, 57f, 0f), Vector3.one);
                for (int y = 0; y < 128; y++)
                {
                    for (int x = 0; x < 128; x++)
                    {
                        Vector3 point = new(-2f + (x + .5f) / 32f, 0f, -2f + (y + .5f) / 32f);
                        feet.SetPixel(x, y, Encode(point));
                        light.SetPixel(x, y, Encode(localToWorld.MultiplyPoint3x4(point)));
                    }
                }

                feet.Apply(false);
                light.Apply(false);
                Graphics.CopyTexture(light, 0, 0, array, 0, 0);
                for (int face = 0; face < 6; face++)
                    room.SetPixels(new Color[16], (CubemapFace)face);

                room.Apply(false);
                Matrix4x4[] matrices = new Matrix4x4[8];
                Vector4[] bounds = new Vector4[8];
                Vector4[] flags = new Vector4[8];
                matrices[0] = localToWorld.inverse;
                bounds[0] = new Vector4(-2f, -2f, .25f, .25f);
                flags[0] = new Vector4(1f, 0f, 0f, 0f);
                Shader.SetGlobalMatrixArray("_FerrofluidMenuLightWorldToLocal", matrices);
                Shader.SetGlobalVectorArray("_FerrofluidMenuLightBounds", bounds);
                Shader.SetGlobalVectorArray("_FerrofluidMenuLightFlags", flags);
                Shader.SetGlobalFloat("_FerrofluidMenuLightCount", 1f);
                Shader.SetGlobalFloat("_FerrofluidParabolaReflectionEnabled", 0f);
                Shader.SetGlobalTexture("_FerrofluidMenuLightReflections", array);
                Shader.SetGlobalTexture("_FerrofluidFloorReflection", feet);
                Shader.SetGlobalVector("_FerrofluidFloorReflectionBounds", bounds[0]);
                Shader.SetGlobalTexture("_FerrofluidRoomEnvironment", room);
                Shader.EnableKeyword("FERROFLUID_ROOM_REFLECTIONS");
                Shader.DisableKeyword("FERROFLUID_SPLIT_MENU_LIGHT_REFLECTIONS");
                material.EnableKeyword("FERROFLUID_ROOM_REFLECTIONS");
                material.DisableKeyword("FERROFLUID_NO_REFLECTIONS");
                material.SetFloat("_ValidationOutput", 4f);
                float maximumError = 0f;
                float maximumSamePlaneError = 0f;
                foreach (Vector3 origin in new[] { new Vector3(.1f, .009f, .5f), new Vector3(.1f, .35f, .5f), new Vector3(-.2f, .7f, .25f) })
                {
                    foreach (Vector3 normal in new[] { Vector3.back, new Vector3(.2f, .1f, -1f).normalized })
                    {
                        foreach (float eyeX in new[] { -.032f, .032f })
                        {
                            Vector3 eye = new(eyeX, 1.6f, -1f);
                            Vector3 ray = Vector3.Reflect((origin - eye).normalized, normal);
                            Check(ray.y < -.0001f, "The comparison view must reflect toward the floor.");
                            Vector3 floorHit = origin + ray * (-origin.y / ray.y);
                            Vector3 feetHit = origin + ray * ((.005f - origin.y) / ray.y);
                            Color core = Sample(new Vector4(0f, 0f, 1f, 1f), 0f);
                            Color coplanarFeet = Sample(new Vector4(0f, 1f, 0f, 1f), 0f);
                            Color raisedFeet = Sample(new Vector4(0f, 1f, 0f, 1f), .005f);
                            maximumError = Mathf.Max(maximumError, Error(core, Encode(floorHit)));
                            maximumError = Mathf.Max(maximumError, Error(raisedFeet, Encode(feetHit)));
                            maximumSamePlaneError = Mathf.Max(maximumSamePlaneError, Error(core, coplanarFeet));
                            Debug.Log($"[MenuLightReflectionDepthValidation] origin={origin:F4} normal={normal:F4} eyeX={eyeX:R} floorHit={floorHit:F6} feetHit={feetHit:F6} floor={core:F6} feet={raisedFeet:F6}");

                            Color Sample(Vector4 strengths, float feetY)
                            {
                                Shader.SetGlobalVector("_FerrofluidReflectionStrengths", strengths);
                                material.SetVector("_FerrofluidReflectionStrengths", strengths);
                                Shader.SetGlobalFloat("_FerrofluidFloorReflectionY", feetY);
                                material.SetVector("_ValidationWorldPosition", origin);
                                material.SetVector("_ValidationCameraPosition", eye);
                                Color[] pixels = FerrofluidShadingValidation.Capture(material, normal, normal, 0f, 0f, "floor-feet-depth", 8, false);
                                return pixels[pixels.Length / 2];
                            }
                        }
                    }
                }

                Debug.Log($"[MenuLightReflectionDepthValidation] maximumOracleError={maximumError:R} maximumCoplanarDifference={maximumSamePlaneError:R}");
                Check(maximumError < .002f, "Each reflected marker must agree with its world-space ray/plane intersection.");
                Check(maximumSamePlaneError < .002f, "Coplanar feet and translated/rotated floor-light markers must agree for both eye positions.");
                Debug.Log("[MenuLightReflectionDepthValidation] PASS: matched spatial markers and the 5mm feet-plane offset for two simulated eye positions; not an XR-device validation.");
            }
            finally
            {
                RenderTexture.active = previous;
                GL.sRGBWrite = previousSrgb;
                if (split)
                    Shader.EnableKeyword("FERROFLUID_SPLIT_MENU_LIGHT_REFLECTIONS");
                else
                    Shader.DisableKeyword("FERROFLUID_SPLIT_MENU_LIGHT_REFLECTIONS");

                array.Release();
                Object.DestroyImmediate(array);
                Object.DestroyImmediate(feet);
                Object.DestroyImmediate(light);
                Object.DestroyImmediate(room);
                Object.DestroyImmediate(material);
            }
        }

        private static Color Encode(Vector3 point)
            => new(.5f + .15f * point.x, .5f + .15f * point.z, .25f + .05f * point.x + .07f * point.z, 1f);

        private static float Error(Color a, Color b)
            => Mathf.Max(Mathf.Abs(a.r - b.r), Mathf.Abs(a.g - b.g), Mathf.Abs(a.b - b.b));

        private static void Check(bool condition, string message)
        {
            if (!condition)
                throw new Exception(message);
        }
    }
}

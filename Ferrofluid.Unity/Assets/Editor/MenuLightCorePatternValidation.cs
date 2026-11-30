using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChromaGLS.FerrofluidBundle
{
    internal static class MenuLightCorePatternValidation
    {
        private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        private const int PatternResolution = 1024;

        public static void Run() => FerrofluidValidationRunner.Run(typeof(MenuLightCorePatternValidation));

        private static void RunRuntime()
        {
            Assembly plugin = FerrofluidValidationRuntime.CreateConfig().GetType().Assembly;
            Type renderer = plugin.GetType("ChromaGLS.Settings.MenuLightRenderer", true);
            object appearance = plugin.GetType("ChromaGLS.Settings.ParabolicFloorLightSettings", true)
                .GetField("FloorDefault", Members).GetValue(null);
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Editor/MenuLightCompositionReference.shader");
            Material core = null;
            Material otherCore = null;
            Material halo = null;
            RenderTexture target = new(PatternResolution, PatternResolution, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            Texture2D readback = new(PatternResolution, PatternResolution, TextureFormat.RGBAFloat, false, true);
            RenderTexture previous = RenderTexture.active;
            try
            {
                Check(shader != null && shader.isSupported && target.Create(), "The pattern validation GPU target and reference shader must be available.");
                CheckPhysicalScale(plugin);
                core = (Material)renderer.GetMethod("CreateCoreMaterial", Members).Invoke(null, new[] { (object)shader, appearance });
                Check(
                    core.mainTexture.width == PatternResolution && core.mainTexture.height == PatternResolution,
                    "The shared core pattern must load at 1024 by 1024 pixels.");
                Graphics.Blit(core.mainTexture, target);
                Color[] pixels = Pixels(target, readback);
                float minimum = 1f;
                float maximum = 0f;
                foreach (Color pixel in pixels)
                {
                    minimum = Mathf.Min(minimum, pixel.a);
                    maximum = Mathf.Max(maximum, pixel.a);
                }

                Debug.Log($"[MenuLightCorePatternValidation] core texture alpha minimum={minimum:R} maximum={maximum:R}");
                Check(maximum - minimum > .03f, "The light core must have a nonuniform circle pattern.");
                Check(minimum < .20f, "The circle pattern must reach the additional fifty percent darkness.");
                Check(minimum >= .05f && maximum <= 1.001f, "The circle pattern must modulate emission without cutting holes in the light.");
                foreach (Color pixel in pixels)
                {
                    Check(
                        Mathf.Abs(pixel.r - 1f) < .002f && Mathf.Abs(pixel.g - 1f) < .002f && Mathf.Abs(pixel.b - 1f) < .002f,
                        "The native MAIN_TEXTURE variant reads alpha; the pattern must not tint RGB.");
                }

                otherCore = (Material)renderer.GetMethod("CreateCoreMaterial", Members).Invoke(null, new[] { (object)shader, appearance });
                Check(core.mainTexture == otherCore.mainTexture, "Light cores must share one stationary pattern texture.");
                halo = (Material)renderer.GetMethod("CreateGlowMaterial", Members).Invoke(null, new[] { (object)shader, appearance });
                Graphics.Blit(halo.mainTexture, target);
                foreach (Color pixel in Pixels(target, readback))
                {
                    Check(
                        Mathf.Abs(pixel.r - 1f) < .002f && Mathf.Abs(pixel.g - 1f) < .002f
                            && Mathf.Abs(pixel.b - 1f) < .002f && Mathf.Abs(pixel.a - 1f) < .002f,
                        "The fog/halo material must remain unpatterned.");
                }

                Debug.Log("[MenuLightCorePatternValidation] PASS: nonuniform subtle core alpha, neutral RGB, shared texture, unpatterned halo.");
            }
            finally
            {
                RenderTexture.active = previous;
                if (core != null)
                    Object.DestroyImmediate(core);
                if (otherCore != null)
                    Object.DestroyImmediate(otherCore);
                if (halo != null)
                    Object.DestroyImmediate(halo);
                plugin.GetType("ChromaGLS.Settings.MenuLightCorePattern")?.GetMethod("Release", Members)?.Invoke(null, null);
                Object.DestroyImmediate(readback);
                target.Release();
                Object.DestroyImmediate(target);
            }
        }

        private static void CheckPhysicalScale(Assembly plugin)
        {
            Type dataType = plugin.GetType("ChromaGLS.Settings.ParabolicFloorLightMeshData", true);
            object data = Activator.CreateInstance(
                dataType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                new object[]
                {
                    new[] { Vector3.zero, new Vector3(2f, 0f, 0f), new Vector3(0f, 0f, 2f) },
                    new[] { 0, 1, 2 },
                    new[] { Color.white, Color.white, Color.white },
                    new Vector2[3],
                }, null);
            Mesh mesh = (Mesh)plugin.GetType("ChromaGLS.Settings.MenuLightCorePattern", true)
                .GetMethod("CreateMesh", Members).Invoke(null, new[] { data, "Pattern physical scale validation" });
            try
            {
                Vector2[] uv = mesh.uv;
                Check(
                    Vector2.Distance(uv[0], Vector2.zero) < .000001f
                        && Vector2.Distance(uv[1], Vector2.right) < .000001f
                        && Vector2.Distance(uv[2], Vector2.up) < .000001f,
                    "One pattern repeat must span two meters, doubling both circle diameters and line widths.");
                Debug.Log("[MenuLightCorePatternValidation] PASS: one repeat spans two meters on the production core mesh.");
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        private static Color[] Pixels(RenderTexture target, Texture2D readback)
        {
            RenderTexture.active = target;
            readback.ReadPixels(new Rect(0f, 0f, target.width, target.height), 0, 0);
            readback.Apply();
            return readback.GetPixels();
        }

        private static void Check(bool condition, string message)
        {
            if (!condition)
                throw new Exception(message);
        }
    }
}

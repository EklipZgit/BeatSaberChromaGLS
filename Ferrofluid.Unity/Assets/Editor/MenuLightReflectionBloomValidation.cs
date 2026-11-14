using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChromaGLS.FerrofluidBundle
{
    internal static class MenuLightReflectionBloomValidation
    {
        private const int Size = 32;

        public static void Run() => FerrofluidValidationRunner.Run(typeof(MenuLightReflectionBloomValidation));

        private static void RunRuntime() => Validate();

        internal static void Validate(Shader shader = null)
        {
            string directory = FerrofluidValidationArtifacts.CreateRunDirectory("menu-light-bloom");
            Debug.Log($"[MenuLightReflectionBloomValidation] captureDirectory={directory}");
            RenderTexture previous = RenderTexture.active;
            bool previousSrgb = GL.sRGBWrite;
            List<Object> owned = new();
            using StreamWriter report = new(Path.Combine(directory, "samples.csv"));
            report.WriteLine("case,pixels,maximumAbsoluteError");
            try
            {
                GL.sRGBWrite = false;
                Material material = Own(new Material(shader != null ? shader : AssetDatabase.LoadAssetAtPath<Shader>("Assets/ParabolicFloorReflection.shader")));
                int pass = material.FindPass("REFLECTION_BLOOM_COMPOSITE");
                if (pass < 0)
                    throw new Exception("The reflection bloom composite pass must exist.");
                Texture2D upload = Own(new Texture2D(Size, Size, TextureFormat.RGBAFloat, false, true));
                Color[] pattern = new Color[Size * Size];
                for (int y = 0; y < Size; y++)
                    for (int x = 0; x < Size; x++)
                        pattern[y * Size + x] = new Color((x + 1) / 8f, (y + 1) / 16f, x < 12 && y > 19 ? .5f : 0f, 0f);
                upload.SetPixels(pattern);
                upload.Apply(false, false);
                RenderTexture source = Target(RenderTextureFormat.ARGBHalf);
                RenderTexture bloom = Target(RenderTextureFormat.RGB111110Float);
                RenderTexture destination = Target(RenderTextureFormat.RGB111110Float);
                material.SetTexture("_ReflectionBloom", bloom);
                material.SetFloat("_ReflectionBloomStrength", .5f);
                Graphics.Blit(upload, source);
                Color[] expected = Read(source);
                Clear(bloom, new Color(.5f, 1f, 2f, 1f));
                for (int index = 0; index < expected.Length; index++)
                    expected[index] += new Color(.25f, .5f, 1f, 1f);
                Check("spatial-hdr-add", expected);
                Uniform("hdr", new Color(4f, .25f, .125f, 0f), Color.clear, new Color(4f, .25f, .125f, 1f));
                Uniform("black", Color.clear, Color.clear, new Color(0f, 0f, 0f, 1f));
                Uniform("linear-add", new Color(4f, .25f, .125f, 0f), new Color(1f, 2f, 3f, 1f), new Color(4.5f, 1.25f, 1.625f, 1f));
                Debug.Log("[MenuLightReflectionBloomValidation] PASS: spatial UVs, unclamped HDR, exact black, and linear bloom addition.");

                void Uniform(string name, Color sourceColor, Color bloomColor, Color expectedColor)
                {
                    Clear(source, sourceColor);
                    Clear(bloom, bloomColor);
                    Color[] values = new Color[Size * Size];
                    for (int index = 0; index < values.Length; index++)
                        values[index] = expectedColor;
                    Check(name, values);
                }

                void Check(string name, Color[] values)
                {
                    Clear(destination, new Color(8f, 8f, 8f, 1f));
                    Graphics.Blit(source, destination, material, pass);
                    Color[] actual = Read(destination);
                    float maximum = 0f;
                    for (int index = 0; index < actual.Length; index++)
                        for (int channel = 0; channel < 4; channel++)
                            maximum = float.IsNaN(actual[index][channel]) || float.IsInfinity(actual[index][channel])
                                ? float.PositiveInfinity
                                : Mathf.Max(maximum, Mathf.Abs(actual[index][channel] - values[index][channel]));
                    report.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0},{1},{2:R}", name, actual.Length, maximum));
                    report.Flush();
                    // All marker values and sums are exactly representable in the packed HDR target.
                    if (maximum > .00001f)
                        throw new Exception($"{name}: reflection bloom must preserve spatial HDR pixels (error {maximum:R}).");
                }

                Color[] Read(RenderTexture texture)
                {
                    RenderTexture converted = Target(RenderTextureFormat.ARGBFloat);
                    Texture2D readback = Own(new Texture2D(Size, Size, TextureFormat.RGBAFloat, false, true));
                    Graphics.Blit(texture, converted);
                    RenderTexture.active = converted;
                    readback.ReadPixels(new Rect(0, 0, Size, Size), 0, 0, false);
                    readback.Apply(false, false);
                    return readback.GetPixels();
                }

                void Clear(RenderTexture texture, Color color)
                {
                    RenderTexture.active = texture;
                    GL.Clear(false, true, color);
                }

                RenderTexture Target(RenderTextureFormat format)
                {
                    RenderTexture target = Own(new RenderTexture(Size, Size, 0, format, RenderTextureReadWrite.Linear)
                    {
                        filterMode = FilterMode.Bilinear,
                        wrapMode = TextureWrapMode.Clamp,
                    });
                    if (!target.Create())
                        throw new Exception("The reflection regression target must allocate.");
                    return target;
                }

                T Own<T>(T value) where T : Object
                {
                    owned.Add(value);
                    return value;
                }
            }
            finally
            {
                RenderTexture.active = previous;
                GL.sRGBWrite = previousSrgb;
                foreach (Object value in owned)
                {
                    if (value is RenderTexture target)
                        target.Release();
                    Object.DestroyImmediate(value);
                }
            }
        }
    }
}

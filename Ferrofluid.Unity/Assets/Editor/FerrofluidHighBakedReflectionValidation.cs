using System;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using Object = UnityEngine.Object;

namespace ChromaGLS.FerrofluidBundle
{
    internal static class FerrofluidHighBakedReflectionValidation
    {
        private const int HighBakedRoomSize = 1024;
        private const int UltraBakedRoomSize = 2048;
        private const int SourceRoomSize = 2048;
        private static readonly string[] Faces = { "positiveX", "negativeX", "positiveY", "negativeY", "positiveZ", "negativeZ" };

        public static void Run() => FerrofluidValidationRunner.Run(typeof(FerrofluidHighBakedReflectionValidation));

        private static void RunRuntime()
        {
            Assembly plugin = FerrofluidValidationRuntime.CreateConfig().GetType().Assembly;
            AssetBundle bundle = FerrofluidValidationRuntime.LoadReflectionPack()
                ?? throw new InvalidOperationException("CHROMAGLS_REFLECTION_PACK must point at a loadable reflection pack.");
            Check(bundle != null, "The reflection pack must load before checking High assets.");
            Material probe = null;
            RenderTexture target = null;
            Texture2D read = null;
            RenderTexture previous = RenderTexture.active;
            bool previousSrgb = GL.sRGBWrite;
            try
            {
                Cubemap low = bundle.LoadAsset<Cubemap>("assets/generated/room-reflections-on.cubemap");
                Check(low != null && low.width == 512, "The existing Low room map must remain available.");
                Cubemap on = bundle.LoadAsset<Cubemap>("assets/generated/room-reflections-high-on.cubemap");
                Cubemap off = bundle.LoadAsset<Cubemap>("assets/generated/room-reflections-high-off.cubemap");
                Cubemap ultraOn = bundle.LoadAsset<Cubemap>("assets/generated/room-reflections-ultra-on.cubemap");
                Cubemap ultraOff = bundle.LoadAsset<Cubemap>("assets/generated/room-reflections-ultra-off.cubemap");
                Texture2D feet = bundle.LoadAsset<Texture2D>("assets/generated/floor-feet.asset");
                TextAsset metadata = bundle.LoadAsset<TextAsset>("assets/generated/room-reflections-high.json");
                TextAsset ultraMetadata = bundle.LoadAsset<TextAsset>("assets/generated/room-reflections-ultra.json");
                Check(on != null && off != null && ultraOn != null && ultraOff != null && feet != null && metadata != null && ultraMetadata != null, "High and Ultra must include separate room and provenance assets with shared feet, not reuse Low.");
                Check(on.width == 1024 && off.width == 1024 && on.mipmapCount == 11 && off.mipmapCount == 11, "High room maps must be full-mip 1024 cubemaps for both neon states.");
                Check(ultraOn.width == 2048 && ultraOff.width == 2048 && ultraOn.mipmapCount == 12 && ultraOff.mipmapCount == 12, "Ultra room maps must be full-mip 2048 cubemaps for both neon states.");
                Check(feet.width == 512 && feet.height == 512 && feet.mipmapCount == 10, "High and Ultra feet must use the shared cropped 512 texture and full mip chain.");
                Check(on.graphicsFormat == GraphicsFormat.E5B9G9R9_UFloatPack32
                    && off.graphicsFormat == GraphicsFormat.E5B9G9R9_UFloatPack32
                    && ultraOn.graphicsFormat == GraphicsFormat.E5B9G9R9_UFloatPack32
                    && ultraOff.graphicsFormat == GraphicsFormat.E5B9G9R9_UFloatPack32
                    && feet.graphicsFormat == GraphicsFormat.E5B9G9R9_UFloatPack32, "All baked maps must retain packed HDR format.");
                Check(!on.isReadable && !off.isReadable && !ultraOn.isReadable && !ultraOff.isReadable && !feet.isReadable, "Baked maps must not keep duplicate CPU-readable textures at runtime.");
                Check(on.filterMode == FilterMode.Trilinear && off.filterMode == FilterMode.Trilinear
                    && ultraOn.filterMode == FilterMode.Trilinear && ultraOff.filterMode == FilterMode.Trilinear
                    && feet.filterMode == FilterMode.Trilinear, "Baked maps must retain mip-filtered sampling.");
                JObject manifest = JObject.Parse(metadata.text);
                JObject processing = (JObject)manifest["roomRadianceProcessing"];
                Check(processing != null && processing.Value<int>("sourceCaptureFaceSize") == 4096, "High provenance must describe the fresh native 4096 source, not an upscale.");
                Check(((JObject)processing["sourceFilesSha256"]).Count == 25, "High provenance must identify every composed on/off face, isolated logo face and feet source.");
                Check(manifest.Value<int>("faceSize") == 1024
                    && manifest["floorReflection"].Value<int>("width") == 512
                    && manifest["floorReflection"].Value<int>("height") == 512, "The bundled mapping manifest must describe actual High dimensions.");
                JObject ultraManifest = JObject.Parse(ultraMetadata.text);
                Check(ultraManifest.Value<int>("faceSize") == 2048
                    && ultraManifest["floorReflection"].Value<int>("width") == 512
                    && ultraManifest["floorReflection"].Value<int>("height") == 512, "The bundled mapping manifest must describe actual Ultra dimensions.");
                probe = new Material(AssetDatabase.LoadAssetAtPath<Shader>("Assets/FerrofluidBakedProbe.shader"));
                target = new RenderTexture(1, 1, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
                Check(target.Create(), "The HDR readback target must be available.");
                read = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
                GL.sRGBWrite = false;
                foreach ((string state, Cubemap cube) pair in new[] { ("on", on), ("off", off) })
                {
                    for (int face = 0; face < 6; face++)
                    {
                        Texture2D source = Source(pair.state + "-" + face + "-" + Faces[face] + ".exr", SourceRoomSize);
                        Color[] sourcePixels = source.GetPixels();
                        foreach ((int x, int y) pixel in new[] { (128, 128), (384, 384), (512, 512), (768, 384), (896, 896) })
                        {
                            Vector3 ray = Ray(face, pixel.x, pixel.y, HighBakedRoomSize);
                            Color expected = FerrofluidBakedRoomReflectionValidation.BoxPixel(sourcePixels, SourceRoomSize, pixel.x, pixel.y);
                            Color actual = FerrofluidBakedRoomReflectionValidation.ReadCube(probe, target, read, pair.cube, ray, 0f);
                            Match(actual, expected, pair.state + "/" + Faces[face] + " texel " + pixel);
                        }

                        Color mip = FerrofluidBakedRoomReflectionValidation.ReadCube(probe, target, read, pair.cube, Ray(face, 512, 512, HighBakedRoomSize), 5f);
                        Check(mip.maxColorComponent > 0f, "Every High face must retain captured room radiance through its mip chain.");
                    }
                }

                foreach ((string state, Cubemap cube) pair in new[] { ("on", ultraOn), ("off", ultraOff) })
                {
                    for (int face = 0; face < 6; face++)
                    {
                        Texture2D source = Source(pair.state + "-" + face + "-" + Faces[face] + ".exr", SourceRoomSize);
                        Color[] sourcePixels = source.GetPixels();
                        foreach ((int x, int y) pixel in new[] { (256, 256), (768, 768), (1024, 1024), (1536, 768), (1792, 1792) })
                        {
                            Vector3 ray = Ray(face, pixel.x, pixel.y, UltraBakedRoomSize);
                            Color expected = sourcePixels[(pixel.y * SourceRoomSize) + pixel.x];
                            Color actual = FerrofluidBakedRoomReflectionValidation.ReadCube(probe, target, read, pair.cube, ray, 0f);
                            Match(actual, expected, pair.state + " ultra/" + Faces[face] + " texel " + pixel);
                        }

                        Color mip = FerrofluidBakedRoomReflectionValidation.ReadCube(probe, target, read, pair.cube, Ray(face, 1024, 1024, UltraBakedRoomSize), 5f);
                        Check(mip.maxColorComponent > 0f, "Every Ultra face must retain captured room radiance through its mip chain.");
                    }
                }

                ValidateLogo(probe, target, read, on, off, HighBakedRoomSize, true, "High");
                ValidateLogo(probe, target, read, ultraOn, ultraOff, UltraBakedRoomSize, false, "Ultra");
                ValidateFeet(feet);
                Debug.Log("[FerrofluidHighBakedReflectionValidation] PASS: distinct 1024 High and 2048 Ultra room pairs, shared 512 feet, full packed-HDR mips, GPU-only residency, genuine-source provenance, all-six-face orientation, neon switching and planar pixel content.");
            }
            finally
            {
                RenderTexture.active = previous;
                GL.sRGBWrite = previousSrgb;
                if (target != null)
                {
                    target.Release();
                    Object.DestroyImmediate(target);
                }
                if (read != null)
                    Object.DestroyImmediate(read);
                if (probe != null)
                    Object.DestroyImmediate(probe);
                bundle.Unload(true);
            }
        }

        private static void ValidateLogo(Material material, RenderTexture target, Texture2D read, Cubemap on, Cubemap off, int bakedSize, bool downsample, string tier)
        {
            Color[] onSource = Source("on-4-positiveZ.exr", SourceRoomSize).GetPixels();
            Color[] offSource = Source("off-4-positiveZ.exr", SourceRoomSize).GetPixels();
            Color[] onPixels = downsample ? FerrofluidBakedRoomReflectionValidation.BoxDownsample2x2(onSource, SourceRoomSize) : onSource;
            Color[] offPixels = downsample ? FerrofluidBakedRoomReflectionValidation.BoxDownsample2x2(offSource, SourceRoomSize) : offSource;
            int peak = 0;
            float delta = 0f;
            for (int index = 0; index < onPixels.Length; index++)
            {
                float difference = onPixels[index].r - offPixels[index].r;
                if (difference > delta)
                {
                    delta = difference;
                    peak = index;
                }
            }

            Check(delta > 0.2f, "The captured flickering neon must remain distinct in " + tier + " on/off sources.");
            Vector3 ray = Ray(4, peak % bakedSize, peak / bakedSize, bakedSize);
            Match(FerrofluidBakedRoomReflectionValidation.ReadCube(material, target, read, on, ray, 0f), onPixels[peak], tier + " neon on");
            Match(FerrofluidBakedRoomReflectionValidation.ReadCube(material, target, read, off, ray, 0f), offPixels[peak], tier + " neon off");
        }

        private static void ValidateFeet(Texture2D feet)
        {
            RenderTexture full = new(512, 512, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            Texture2D copy = new(512, 512, TextureFormat.RGBAFloat, false, true);
            RenderTexture previous = RenderTexture.active;
            try
            {
                Graphics.Blit(feet, full);
                RenderTexture.active = full;
                copy.ReadPixels(new Rect(0f, 0f, 512f, 512f), 0, 0);
                copy.Apply(false, false);
                Color[] pixels = copy.GetPixels();
                float maximum = 0f;
                foreach (Color pixel in pixels)
                    maximum = Mathf.Max(maximum, pixel.maxColorComponent);
                Check(maximum > 0f, "The shared cropped feet texture must contain reflected light.");
                for (int y = 0; y < 512; y++)
                {
                    for (int x = 0; x < 512; x++)
                    {
                        if (x >= 4 && x < 508 && y >= 4 && y < 508)
                            continue;
                        Check(pixels[(y * 512) + x].maxColorComponent <= 0.0001f, "The shared cropped feet texture must keep a four-texel black border.");
                    }
                }
            }
            finally
            {
                RenderTexture.active = previous;
                full.Release();
                Object.DestroyImmediate(full);
                Object.DestroyImmediate(copy);
            }
        }

        private static Vector3 Ray(int face, int x, int y, int bakedSize)
            => FerrofluidBakedRoomReflectionValidation.FaceDirection(face, (2f * (x + 0.5f) / bakedSize) - 1f, (2f * (y + 0.5f) / bakedSize) - 1f).normalized;

        private static Texture2D Source(string name, int size)
        {
            Texture2D source = FerrofluidBakedRoomReflectionValidation.EnsureSourceImport("RoomReflectionsHigh", name);
            Check(source != null && source.width == size && source.height == size, "High source imports must retain their intended dimensions: " + name);
            return source;
        }

        private static void Match(Color actual, Color expected, string description)
        {
            float tolerance = Mathf.Max(expected.r, Mathf.Max(expected.g, expected.b)) / 256f + 0.002f;
            Check(FerrofluidBakedRoomReflectionValidation.Close(actual, expected, tolerance), description + " actual=" + actual.ToString("F6") + " expected=" + expected.ToString("F6"));
        }

        private static void Check(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}

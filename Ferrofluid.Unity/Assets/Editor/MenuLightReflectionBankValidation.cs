using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ChromaGLS.FerrofluidBundle
{
    // Bank-split reflection layout: each RenderTexture bank stays under the guaranteed
    // per-resource bound, so the collection publishes up to eight arrays and a per-light
    // bank/slice index instead of one monolithic atlas.
    internal static class MenuLightReflectionBankValidation
    {
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private const string SplitKeyword = "FERROFLUID_SPLIT_MENU_LIGHT_REFLECTIONS";

        public static void Run() => FerrofluidValidationRunner.Run(typeof(MenuLightReflectionBankValidation));

        // The compiled variant lives in the core bundle embedded into the plugin assembly;
        // prove the shipped shader, not only the project source, carries the split path.
        public static void RunBundled() => FerrofluidValidationRunner.Run(typeof(BundledShaderValidation));

        public static void RunCacheBanks() => FerrofluidValidationRunner.Run(typeof(BankCacheValidation));

        private static void RunRuntime()
        {
            using (BankGlobals saved = new())
            {
                ValidateBankSampling();
            }

            Debug.Log("[MenuLightReflectionBankValidation] PASS: split banks resolve through the shared sampler and per-light indices.");
        }

        private static void ValidateBankSampling(Shader overrideShader = null)
        {
            Shader shader = overrideShader != null ? overrideShader : AssetDatabase.LoadAssetAtPath<Shader>("Assets/FerrofluidSurface.shader");
            Material material = new(shader);
            Cubemap blackRoom = new(4, TextureFormat.RGBAHalf, false);
            RenderTexture[] banks = new RenderTexture[8];
            Matrix4x4[] matrices = new Matrix4x4[8];
            Vector4[] bounds = new Vector4[8];
            Vector4[] flags = new Vector4[8];
            try
            {
                for (int face = 0; face < 6; face++)
                    blackRoom.SetPixels(new Color[16], (CubemapFace)face);

                blackRoom.Apply(false);
                GL.sRGBWrite = false;
                Shader.SetGlobalTexture("_FerrofluidRoomEnvironment", blackRoom);
                Shader.SetGlobalTexture("_FerrofluidFloorReflection", Texture2D.blackTexture);
                Shader.SetGlobalVector("_FerrofluidFloorReflectionBounds", new Vector4(-2f, -2f, 0.25f, 0.25f));
                Shader.SetGlobalFloat("_FerrofluidFloorReflectionY", 0f);
                Shader.SetGlobalTexture("_FerrofluidParabolaReflection", Texture2D.whiteTexture);
                Shader.SetGlobalVector("_FerrofluidParabolaReflectionBounds", new Vector4(-2f, -2f, 0.25f, 0.25f));
                Shader.SetGlobalFloat("_FerrofluidParabolaReflectionY", 0f);
                Shader.SetGlobalFloat("_FerrofluidParabolaReflectionEnabled", 0f);
                Shader.EnableKeyword("FERROFLUID_ROOM_REFLECTIONS");
                material.EnableKeyword("FERROFLUID_ROOM_REFLECTIONS");
                material.SetFloat("_ValidationOutput", 4f);
                SetStrengths(new Vector4(0f, 0f, 1f, 1f));
                for (int index = 0; index < 8; index++)
                {
                    matrices[index] = Matrix4x4.identity;
                    bounds[index] = new Vector4(-2f, -2f, 0.25f, 0.25f);
                }

                Vector3 origin = new(0f, 1f, 0f);
                Vector3 view = Vector3.down;

                // Two single-slice banks: light 1 must come from the second resource.
                banks[0] = Marker(1, new Color(2f, 0f, 0f));
                banks[1] = Marker(1, new Color(0f, 3f, 0f));
                BindBanks(banks, 2);
                SetSplit(material, true);
                flags[0].x = 1f;
                flags[0].w = 0f;
                flags[1].x = 1f;
                flags[1].w = 8f;
                Publish(2);
                Sample("two-bank HDR sum", origin, view, Vector3.up, new Color(2f, 3f, 0f));
                Publish(1);
                Sample("count excludes second bank slot", origin, view, Vector3.up, new Color(2f, 0f, 0f));
                flags[0].x = 0f;
                Publish(2);
                Sample("per-light flag across banks", origin, view, Vector3.up, new Color(0f, 3f, 0f));
                flags[0].x = 1f;
                Publish(2);
                Shader.SetGlobalFloat("_FerrofluidParabolaReflectionEnabled", 1f);
                Sample("split collection replaces legacy", origin, view, Vector3.up, new Color(2f, 3f, 0f));
                Shader.SetGlobalFloat("_FerrofluidParabolaReflectionEnabled", 0f);
                Publish(0);
                Sample("empty split collection", origin, view, Vector3.up, Color.black);
                Publish(2);

                // Eight single-slice banks: every bank index must resolve independently.
                banks[2] = Marker(1, new Color(0f, 0f, 4f));
                banks[3] = Marker(1, new Color(5f, 0f, 0f));
                banks[4] = Marker(1, new Color(0f, 6f, 0f));
                banks[5] = Marker(1, new Color(0f, 0f, 7f));
                banks[6] = Marker(1, new Color(8f, 0f, 0f));
                banks[7] = Marker(1, new Color(0f, 9f, 0f));
                BindBanks(banks, 8);
                for (int index = 0; index < 8; index++)
                {
                    flags[index].x = 1f;
                    flags[index].w = index * 8f;
                }

                Publish(8);
                Sample("eight-bank HDR sum", origin, view, Vector3.up, new Color(15f, 18f, 11f));
                Color[] singles =
                {
                    new Color(2f, 0f, 0f), new Color(0f, 3f, 0f), new Color(0f, 0f, 4f),
                    new Color(5f, 0f, 0f), new Color(0f, 6f, 0f), new Color(0f, 0f, 7f),
                    new Color(8f, 0f, 0f), new Color(0f, 9f, 0f),
                };
                for (int index = 0; index < 8; index++)
                {
                    for (int other = 0; other < 8; other++)
                        flags[other].x = other == index ? 1f : 0f;

                    Publish(8);
                    Sample("bank " + index + " only", origin, view, Vector3.up, singles[index]);
                }

                // Capacity above one: flags.w carries the packed bank/slice slot independently per light.
                for (int index = 0; index < 8; index++)
                {
                    if (banks[index] != null)
                    {
                        banks[index].Release();
                        Object.DestroyImmediate(banks[index]);
                        banks[index] = null;
                    }
                }

                banks[0] = Marker(2, new Color(2f, 0f, 0f), new Color(0f, 3f, 0f));
                banks[1] = Marker(2, new Color(0f, 0f, 4f), new Color(5f, 0f, 0f));
                BindBanks(banks, 2);
                SetSplit(material, true);
                for (int index = 0; index < 8; index++)
                    flags[index].x = 0f;

                flags[0].w = 0f;
                flags[1].w = 1f;
                flags[2].w = 8f;
                flags[0].x = 1f;
                Publish(3);
                Sample("bank0 slice0", origin, view, Vector3.up, new Color(2f, 0f, 0f));
                flags[0].x = 0f;
                flags[1].x = 1f;
                Publish(3);
                Sample("bank0 slice1", origin, view, Vector3.up, new Color(0f, 3f, 0f));
                flags[1].x = 0f;
                flags[2].x = 1f;
                Publish(3);
                Sample("bank1 slice0", origin, view, Vector3.up, new Color(0f, 0f, 4f));
                flags[0].x = 1f;
                flags[1].x = 1f;
                Publish(3);
                Sample("two-bank capacity sum", origin, view, Vector3.up, new Color(2f, 3f, 4f));

                // The collection stays live without the captured room; the missing-pack variant
                // must still sample every bank.
                for (int index = 0; index < 8; index++)
                {
                    if (banks[index] != null)
                    {
                        banks[index].Release();
                        Object.DestroyImmediate(banks[index]);
                        banks[index] = null;
                    }
                }

                banks[0] = Marker(1, new Color(2f, 0f, 0f));
                banks[1] = Marker(1, new Color(0f, 3f, 0f));
                BindBanks(banks, 2);
                SetSplit(material, true);
                flags[2].x = 0f;
                flags[0].w = 0f;
                flags[1].w = 8f;
                flags[0].x = 1f;
                flags[1].x = 1f;
                Publish(2);
                Shader.DisableKeyword("FERROFLUID_ROOM_REFLECTIONS");
                material.DisableKeyword("FERROFLUID_ROOM_REFLECTIONS");
                Shader.EnableKeyword("FERROFLUID_NO_REFLECTIONS");
                material.EnableKeyword("FERROFLUID_NO_REFLECTIONS");
                Sample("no-room variant keeps split lights", origin, view, Vector3.up, new Color(2f, 3f, 0f));
                Shader.DisableKeyword("FERROFLUID_NO_REFLECTIONS");
                material.DisableKeyword("FERROFLUID_NO_REFLECTIONS");
                Sample("default variant keeps split lights", origin, view, Vector3.up, new Color(2f, 3f, 0f));
                Shader.EnableKeyword("FERROFLUID_ROOM_REFLECTIONS");
                material.EnableKeyword("FERROFLUID_ROOM_REFLECTIONS");

                // The unsplit variant must keep sampling the packed single array unchanged.
                for (int index = 0; index < 8; index++)
                {
                    if (banks[index] != null)
                    {
                        banks[index].Release();
                        Object.DestroyImmediate(banks[index]);
                        banks[index] = null;
                    }
                }

                banks[0] = Marker(2, new Color(2f, 0f, 0f), new Color(0f, 3f, 0f));
                BindBanks(banks, 1);
                SetSplit(material, false);
                Publish(2);
                Sample("unsplit two-slice sum", origin, view, Vector3.up, new Color(2f, 3f, 0f));
            }
            finally
            {
                for (int index = 0; index < banks.Length; index++)
                {
                    if (banks[index] != null)
                    {
                        banks[index].Release();
                        Object.DestroyImmediate(banks[index]);
                    }
                }

                RenderTexture.active = null;
                Object.DestroyImmediate(blackRoom);
                Object.DestroyImmediate(material);
            }

            void Publish(int count)
            {
                Shader.SetGlobalFloat("_FerrofluidMenuLightCount", count);
                Shader.SetGlobalMatrixArray("_FerrofluidMenuLightWorldToLocal", matrices);
                Shader.SetGlobalVectorArray("_FerrofluidMenuLightBounds", bounds);
                Shader.SetGlobalVectorArray("_FerrofluidMenuLightFlags", flags);
            }

            void SetStrengths(Vector4 strengths)
            {
                Shader.SetGlobalVector("_FerrofluidReflectionStrengths", strengths);
                material.SetVector("_FerrofluidReflectionStrengths", strengths);
            }

            void Sample(string name, Vector3 sampleOrigin, Vector3 sampleView, Vector3 normal, Color expected)
            {
                material.SetVector("_ValidationWorldPosition", sampleOrigin);
                material.SetVector("_ValidationCameraPosition", sampleOrigin + sampleView);
                Color[] pixels = FerrofluidShadingValidation.Capture(material, normal, normal, 0f, 0f, name, 16, false);
                float maximumError = 0f;
                foreach (Color pixel in pixels)
                {
                    for (int channel = 0; channel < 3; channel++)
                    {
                        Check(!float.IsNaN(pixel[channel]) && !float.IsInfinity(pixel[channel]), name + " must remain finite.");
                        maximumError = Mathf.Max(maximumError, Mathf.Abs(pixel[channel] - expected[channel]));
                    }
                }

                Debug.Log($"[MenuLightReflectionBankValidation] {name}: actual={pixels[pixels.Length / 2]:F6} expected={expected:F6} maxError={maximumError:R}");
                Check(maximumError <= 0.01f, name + " must match raw linear HDR within 0.01.");
            }
        }

        private static RenderTexture Marker(int slices, params Color[] colors)
        {
            RenderTexture bank = new(16, 16, 0, RenderTextureFormat.RGB111110Float, RenderTextureReadWrite.Linear)
            {
                dimension = TextureDimension.Tex2DArray,
                volumeDepth = slices,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            Check(bank.Create(), "The marker bank must be supported.");
            for (int slice = 0; slice < slices; slice++)
            {
                Graphics.SetRenderTarget(bank, 0, CubemapFace.Unknown, slice);
                GL.Clear(false, true, colors[slice]);
            }

            RenderTexture.active = null;
            return bank;
        }

        private static void BindBanks(RenderTexture[] banks, int count)
        {
            for (int index = 0; index < 8; index++)
                Shader.SetGlobalTexture(BankName(index), index < count ? banks[index] : null);
        }

        private static string BankName(int index)
            => index == 0 ? "_FerrofluidMenuLightReflections" : "_FerrofluidMenuLightReflections" + index;

        private static void SetSplit(Material material, bool enabled)
        {
            if (enabled)
                Shader.EnableKeyword(SplitKeyword);
            else
                Shader.DisableKeyword(SplitKeyword);

            // The keyword only exists after the shader declares the variant; the pre-fix run must
            // still reach the color assertion instead of failing on an unknown keyword.
            if (Array.IndexOf(material.shader.keywordSpace.keywordNames, SplitKeyword) >= 0)
                material.SetKeyword(new LocalKeyword(material.shader, SplitKeyword), enabled);
        }

        private static void Check(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }

        private static class BundledShaderValidation
        {
            private static void RunRuntime()
            {
                object config = FerrofluidValidationRuntime.CreateConfig();
                Assembly plugin = config.GetType().Assembly;
                using Stream stream = plugin.GetManifestResourceStream("ChromaGLS.Settings.ferrofluid-windows.bundle")!;
                Check(stream != null, "The plugin assembly must embed the ferrofluid bundle.");
                byte[] bundleBytes = new byte[stream.Length];
                int offset = 0;
                while (offset < bundleBytes.Length)
                {
                    int read = stream.Read(bundleBytes, offset, bundleBytes.Length - offset);
                    if (read == 0)
                        throw new EndOfStreamException($"Read {offset} of {bundleBytes.Length} ferrofluid bundle bytes.");

                    offset += read;
                }

                AssetBundle bundle = AssetBundle.LoadFromMemory(bundleBytes);
                try
                {
                    Check(bundle != null, "The embedded bundle must load.");
                    Shader shader = bundle.LoadAsset<Shader>("assets/ferrofluidsurface.shader");
                    Check(shader != null && shader.isSupported, "The bundled surface shader must load and be supported.");
                    using (BankGlobals saved = new())
                    {
                        ValidateBankSampling(shader);
                    }
                }
                finally
                {
                    if (bundle != null)
                        bundle.Unload(true);
                }

                Debug.Log("[MenuLightReflectionBankValidation] PASS: embedded bundle shader carries the split bank path.");
            }
        }

        private static class BankCacheValidation
        {
            private static void RunRuntime()
            {
                using (BankGlobals saved = new())
                {
                    ValidateMixedResolutionBanks();
                }

                Debug.Log("[MenuLightReflectionBankValidation] PASS: mixed close/non-close banks keep category resolutions, packed slots, copies and quality lifecycle correct.");
            }

            private static void ValidateMixedResolutionBanks()
            {
                object config = FerrofluidValidationRuntime.CreateConfig();
                Set(config, "MenuLightsJson", "[]");
                Set(config, "MenuLightDefaultsVersion", 1);
                Assembly plugin = config.GetType().Assembly;
                Type definitionType = plugin.GetType("ChromaGLS.Settings.MenuLightDefinition", true)!;
                Type meshesType = plugin.GetType("ChromaGLS.Settings.MenuLightMeshes", true)!;
                Type cacheType = plugin.GetType("ChromaGLS.Settings.MenuLightReflectionCache", true)!;
                Type enclosureType = plugin.GetType("ChromaGLS.Settings.FerrofluidGrabEnclosure", true)!;
                Type settingsType = plugin.GetType("ChromaGLS.Settings.ParabolicFloorLightSettings", true)!;
                Type qualityType = plugin.GetType("ChromaGLS.Settings.ReflectionQuality", true)!;
                long maximumBytes = (long)cacheType.GetField("MaximumArrayBytes", Static)!.GetValue(null)!;
                object enclosure = Activator.CreateInstance(
                    enclosureType,
                    Instance,
                    null,
                    new object[] { Vector3.zero, 3f, new Vector3(0f, 0f, -3f), Vector3.forward, 0f },
                    null)!;
                IList definitions = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(definitionType))!;
                IDictionary meshes = (IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(typeof(string), meshesType))!;
                object cache = null;
                int calls = 0;
                try
                {
                    Action<RenderTexture, RenderTexture> process = (source, destination) =>
                    {
                        calls++;
                        Graphics.Blit(source, destination);
                    };
                    cache = Activator.CreateInstance(
                        cacheType,
                        Instance,
                        null,
                        new object[] { AssetDatabase.LoadAssetAtPath<Shader>("Assets/ParabolicFloorReflection.shader"), process },
                        null);
                    object red = Definition("red-light", "Square", new Color(2f, 0f, 0f));
                    object green = Definition("green-light", "Sphere", new Color(0f, 3f, 0f));
                    Set(green, "PositionX", 2.1f);
                    definitions.Add(red);
                    definitions.Add(green);
                    meshes.Add("red-light", BuildMeshes(red));
                    meshes.Add("green-light", BuildMeshes(green));
                    object low = Enum.Parse(qualityType, "Low");
                    object high = Enum.Parse(qualityType, "High");
                    object ultra = Enum.Parse(qualityType, "Ultra");
                    object none = Enum.Parse(qualityType, "None");
                    cacheType.GetMethod("SetQuality", Instance)!.Invoke(cache, new[] { low });
                    Sync();

                    RenderTexture lowClose = GlobalBank(0);
                    RenderTexture lowNonClose = GlobalBank(1);
                    CheckBank(lowClose, "Low close bank", 2048, 1, 12);
                    CheckBank(lowNonClose, "Low non-close bank", 1024, 1, 11);
                    Check(BankBytes(lowClose) <= maximumBytes && BankBytes(lowNonClose) <= maximumBytes, "Every Low bank must stay under the guaranteed bound.");
                    Check(Shader.GetGlobalFloat("_FerrofluidMenuLightCount") == 2f, "Both lights stay published.");
                    Check(Shader.IsKeywordEnabled(SplitKeyword), "Mixed resolutions must enable the split variant.");
                    Vector4[] flags = Shader.GetGlobalVectorArray("_FerrofluidMenuLightFlags");
                    Check(flags[0].w == 0f && flags[1].w == 8f, "Low must publish packed bank/slice slots, not a shared slice capacity.");
                    Check(calls == 2, "Each new saved light must bake once.");
                    Sync();
                    Check(calls == 2, "An unchanged sync must not bake.");
                    Check(MipTail(lowClose, 0).r > MipTail(lowClose, 0).g, "The close bank must retain the red light.");
                    Check(MipTail(lowNonClose, 0).g > MipTail(lowNonClose, 0).r, "The non-close bank must retain the green light.");

                    // Crossing into the 3m proximity cube packs both lights into one close bank;
                    // only the light whose category resolution changed rebakes.
                    Set(green, "PositionX", 0f);
                    meshes["green-light"] = BuildMeshes(green);
                    Sync();
                    Check(calls == 3, "Moving a light across the close boundary must rebake only that light.");
                    RenderTexture packedLow = GlobalBank(0);
                    CheckBank(packedLow, "packed Low close bank", 2048, 2, 12);
                    Check(GlobalBank(1) == null, "Two close lights must pack into one Low bank.");
                    Check(!Shader.IsKeywordEnabled(SplitKeyword), "A same-category packed collection must disable the split variant.");
                    flags = Shader.GetGlobalVectorArray("_FerrofluidMenuLightFlags");
                    Check(flags[0].w == 0f && flags[1].w == 1f, "Packed close lights must use adjacent slices in bank zero.");

                    // Crossing back out restores the mixed two-bank layout and rebakes only the mover.
                    Set(green, "PositionX", 2.1f);
                    meshes["green-light"] = BuildMeshes(green);
                    Sync();
                    Check(calls == 4, "Moving back across the close boundary must rebake only the moving light.");
                    CheckBank(GlobalBank(0), "restored Low close bank", 2048, 1, 12);
                    CheckBank(GlobalBank(1), "restored Low non-close bank", 1024, 1, 11);
                    Check(Shader.IsKeywordEnabled(SplitKeyword), "The restored mixed collection must enable the split variant.");

                    // Reorder by stable Id: category banks keep red first even when green is the
                    // first definition, and same-resolution slices copy without baking.
                    object moved = definitions[0]!;
                    definitions.RemoveAt(0);
                    definitions.Add(moved);
                    Sync();
                    Check(calls == 4, "Reordering saved lights must copy, not bake.");
                    Check(MipTail(GlobalBank(0), 0).r > MipTail(GlobalBank(0), 0).g, "The reordered close bank must keep the red light.");
                    Check(MipTail(GlobalBank(1), 0).g > MipTail(GlobalBank(1), 0).r, "The reordered non-close bank must keep the green light.");
                    flags = Shader.GetGlobalVectorArray("_FerrofluidMenuLightFlags");
                    Check(flags[0].w == 8f && flags[1].w == 0f, "Packed slots must follow definition indices after reordering.");

                    RenderTexture oldClose = GlobalBank(0);
                    RenderTexture oldNonClose = GlobalBank(1);
                    cacheType.GetMethod("SetQuality", Instance)!.Invoke(cache, new[] { high });
                    Sync();
                    Check(!oldClose.IsCreated() && !oldNonClose.IsCreated(), "The quality switch must release every Low bank.");
                    CheckBank(GlobalBank(0), "High close bank", 4096, 1, 13);
                    CheckBank(GlobalBank(1), "High non-close bank", 2048, 1, 12);
                    Check(BankBytes(GlobalBank(0)) <= maximumBytes && BankBytes(GlobalBank(1)) <= maximumBytes, "Every High bank must stay under the guaranteed bound.");
                    Check(calls == 6, "High must rebake both category resolutions once.");

                    cacheType.GetMethod("SetQuality", Instance)!.Invoke(cache, new[] { ultra });
                    Sync();
                    CheckBank(GlobalBank(0), "Ultra close bank", 5020, 1, 13);
                    CheckBank(GlobalBank(1), "Ultra non-close bank", 4096, 1, 13);
                    Check(BankBytes(GlobalBank(0)) <= maximumBytes && BankBytes(GlobalBank(1)) <= maximumBytes, "Every Ultra bank must stay under the guaranteed bound.");
                    Check(calls == 8, "Ultra must rebake both category resolutions once.");

                    cacheType.GetMethod("SetQuality", Instance)!.Invoke(cache, new[] { none });
                    Sync();
                    Check(GlobalBank(0) == null && GlobalBank(1) == null, "None must release every procedural bank.");
                    Check(Shader.GetGlobalFloat("_FerrofluidMenuLightCount") == 0f, "None must clear the published collection.");
                    Check(!Shader.IsKeywordEnabled(SplitKeyword), "None must disable the split variant.");
                    Check(calls == 8, "None must perform no postprocessing.");

                    cacheType.GetMethod("SetQuality", Instance)!.Invoke(cache, new[] { low });
                    Sync();
                    CheckBank(GlobalBank(0), "re-enabled Low close bank", 2048, 1, 12);
                    CheckBank(GlobalBank(1), "re-enabled Low non-close bank", 1024, 1, 11);
                    Check(calls == 10, "Re-enabling Low must rebake both saved lights once.");
                    ((IDisposable)cache).Dispose();
                    cache = null;
                    Check(Shader.GetGlobalFloat("_FerrofluidMenuLightCount") == 0f, "Dispose must clear the collection count.");
                    for (int index = 0; index < 8; index++)
                        Check(GlobalBank(index) == null, "Dispose must release bank " + index + ".");

                    Check(!Shader.IsKeywordEnabled(SplitKeyword), "Dispose must disable the split variant.");
                }
                finally
                {
                    if (cache != null)
                        ((IDisposable)cache).Dispose();
                }

                void Sync() => cacheType.GetMethod("Synchronize", Instance)!.Invoke(cache, new object[] { definitions, meshes, true });

                RenderTexture GlobalBank(int index) => (RenderTexture)Shader.GetGlobalTexture(BankName(index))!;

                void CheckBank(RenderTexture bank, string name, int resolution, int slices, int mipCount)
                {
                    Check(bank != null && bank.IsCreated(), name + " must be created.");
                    Check(bank.width == resolution && bank.height == resolution && bank.depth == 0, name + " must match its category resolution without depth.");
                    Check(bank.format == RenderTextureFormat.RGB111110Float && bank.dimension == TextureDimension.Tex2DArray, name + " must stay a packed HDR array.");
                    Check(bank.volumeDepth == slices && bank.useMipMap && bank.mipmapCount == mipCount, name + " needs the planned slices and full mip chain.");
                    Check(bank.filterMode == FilterMode.Trilinear && bank.wrapMode == TextureWrapMode.Clamp && bank.anisoLevel == 16, name + " needs trilinear/clamp/aniso16 filtering.");
                }

                long BankBytes(RenderTexture bank)
                {
                    long bytes = 0;
                    for (int size = bank.width; size > 0; size >>= 1)
                        bytes += (long)size * size * 4;

                    return bytes * bank.volumeDepth;
                }

                Color MipTail(RenderTexture bank, int slice)
                {
                    RenderTexture single = RenderTexture.GetTemporary(1, 1, 0, bank.format, RenderTextureReadWrite.Linear);
                    try
                    {
                        Graphics.CopyTexture(bank, slice, bank.mipmapCount - 1, single, 0, 0);
                        return FerrofluidValidationRuntime.Read(single)[0];
                    }
                    finally
                    {
                        RenderTexture.ReleaseTemporary(single);
                    }
                }

                object Definition(string id, string shape, Color color)
                {
                    object definition = Activator.CreateInstance(definitionType, true)!;
                    Set(definition, "Id", id);
                    Set(definition, "Type", Enum.Parse(plugin.GetType("ChromaGLS.Settings.MenuLightType", true)!, shape));
                    object value = settingsType.GetField("Default", Static)!.GetValue(null)!;
                    foreach ((string field, float amount) in new[]
                    {
                        ("Brightness", 0.6f), ("Red", color.r), ("Green", color.g), ("Blue", color.b),
                        ("BloomWidthScale", 0f), ("BloomBrightness", 0f),
                    })
                    {
                        value = settingsType.GetMethod("With" + field, Instance)!.Invoke(value, new object[] { amount });
                    }

                    Set(definition, "Appearance", value);
                    return definition;
                }

                object BuildMeshes(object definition)
                {
                    object[] arguments = { enclosure, Vector3.zero, Vector3.forward, definition, null! };
                    bool valid = (bool)plugin.GetType("ChromaGLS.Settings.MenuLightGeometry", true)!.GetMethod("TryCreate", Static)!.Invoke(null, arguments)!;
                    Check(valid, "The test light must fit the real enclosure.");
                    return arguments[4];
                }
            }
        }

        private static object Get(object target, string property) => target.GetType().GetProperty(property, Instance)!.GetValue(target)!;

        private static void Set(object target, string property, object value) => target.GetType().GetProperty(property, Instance)!.SetValue(target, value);

        private sealed class BankGlobals : IDisposable
        {
            private readonly Texture[] _banks = new Texture?[8];
            private readonly Texture _room = Shader.GetGlobalTexture("_FerrofluidRoomEnvironment");
            private readonly Texture _floor = Shader.GetGlobalTexture("_FerrofluidFloorReflection");
            private readonly Texture _parabola = Shader.GetGlobalTexture("_FerrofluidParabolaReflection");
            private readonly float _count = Shader.GetGlobalFloat("_FerrofluidMenuLightCount");
            private readonly float _legacy = Shader.GetGlobalFloat("_FerrofluidParabolaReflectionEnabled");
            private readonly float _floorY = Shader.GetGlobalFloat("_FerrofluidFloorReflectionY");
            private readonly float _parabolaY = Shader.GetGlobalFloat("_FerrofluidParabolaReflectionY");
            private readonly Vector4 _floorBounds = Shader.GetGlobalVector("_FerrofluidFloorReflectionBounds");
            private readonly Vector4 _parabolaBounds = Shader.GetGlobalVector("_FerrofluidParabolaReflectionBounds");
            private readonly Vector4 _strengths = Shader.GetGlobalVector("_FerrofluidReflectionStrengths");
            private readonly Matrix4x4[] _matrices = Shader.GetGlobalMatrixArray("_FerrofluidMenuLightWorldToLocal") ?? Array.Empty<Matrix4x4>();
            private readonly Vector4[] _bounds = Shader.GetGlobalVectorArray("_FerrofluidMenuLightBounds") ?? Array.Empty<Vector4>();
            private readonly Vector4[] _flags = Shader.GetGlobalVectorArray("_FerrofluidMenuLightFlags") ?? Array.Empty<Vector4>();
            private readonly bool _roomKeyword = Shader.IsKeywordEnabled("FERROFLUID_ROOM_REFLECTIONS");
            private readonly bool _noRoomKeyword = Shader.IsKeywordEnabled("FERROFLUID_NO_REFLECTIONS");
            private readonly bool _splitKeyword = Shader.IsKeywordEnabled(SplitKeyword);
            private readonly RenderTexture _active = RenderTexture.active;
            private readonly bool _srgb = GL.sRGBWrite;

            internal BankGlobals()
            {
                for (int index = 0; index < _banks.Length; index++)
                    _banks[index] = Shader.GetGlobalTexture(BankName(index));
            }

            public void Dispose()
            {
                for (int index = 0; index < _banks.Length; index++)
                    Shader.SetGlobalTexture(BankName(index), _banks[index]);

                Shader.SetGlobalTexture("_FerrofluidRoomEnvironment", _room);
                Shader.SetGlobalTexture("_FerrofluidFloorReflection", _floor);
                Shader.SetGlobalTexture("_FerrofluidParabolaReflection", _parabola);
                Shader.SetGlobalFloat("_FerrofluidMenuLightCount", _count);
                Shader.SetGlobalFloat("_FerrofluidParabolaReflectionEnabled", _legacy);
                Shader.SetGlobalFloat("_FerrofluidFloorReflectionY", _floorY);
                Shader.SetGlobalFloat("_FerrofluidParabolaReflectionY", _parabolaY);
                Shader.SetGlobalVector("_FerrofluidFloorReflectionBounds", _floorBounds);
                Shader.SetGlobalVector("_FerrofluidParabolaReflectionBounds", _parabolaBounds);
                Shader.SetGlobalVector("_FerrofluidReflectionStrengths", _strengths);
                Shader.SetGlobalMatrixArray("_FerrofluidMenuLightWorldToLocal", _matrices.Length > 0 ? _matrices : new Matrix4x4[8]);
                Shader.SetGlobalVectorArray("_FerrofluidMenuLightBounds", _bounds.Length > 0 ? _bounds : new Vector4[8]);
                Shader.SetGlobalVectorArray("_FerrofluidMenuLightFlags", _flags.Length > 0 ? _flags : new Vector4[8]);
                SetGlobalKeyword("FERROFLUID_ROOM_REFLECTIONS", _roomKeyword);
                SetGlobalKeyword("FERROFLUID_NO_REFLECTIONS", _noRoomKeyword);
                SetGlobalKeyword(SplitKeyword, _splitKeyword);
                RenderTexture.active = _active;
                GL.sRGBWrite = _srgb;
            }

            private static void SetGlobalKeyword(string keyword, bool enabled)
            {
                if (enabled)
                    Shader.EnableKeyword(keyword);
                else
                    Shader.DisableKeyword(keyword);
            }
        }
    }
}

using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChromaGLS.MainMenuReflectionMaps
{
    internal static class BuildMainMenuReflectionMapsBundle
    {
        private const string GeneratedAssetDirectory = "Assets/Generated";
        private const string OnAssetPath = "Assets/Generated/room-reflections-on.cubemap";
        private const string OffAssetPath = "Assets/Generated/room-reflections-off.cubemap";
        private const string FloorFeetAssetPath = "Assets/Generated/floor-feet.asset";
        private const string RoomMetadataPath = "Assets/Generated/room-reflections.json";
        private const string HighOnAssetPath = "Assets/Generated/room-reflections-high-on.cubemap";
        private const string HighOffAssetPath = "Assets/Generated/room-reflections-high-off.cubemap";
        private const string HighFloorFeetAssetPath = "Assets/Generated/floor-feet-high.asset";
        private const string HighRoomMetadataPath = "Assets/Generated/room-reflections-high.json";
        private static readonly string[] FaceNames = { "positiveX", "negativeX", "positiveY", "negativeY", "positiveZ", "negativeZ" };

        public static void BuildWindows()
        {
            if (PlayerSettings.colorSpace != ColorSpace.Linear)
                throw new InvalidOperationException("Build the main-menu reflection maps in Linear color space to preserve the captured HDR radiance used by Beat Saber.");

            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string repositoryRoot = Directory.GetParent(projectRoot).FullName;
            Directory.CreateDirectory(GeneratedAssetDirectory);
            BakeTier(
                Path.Combine(projectRoot, "SourceTextures", "RoomReflections"), "Assets/Generated/RoomReflections",
                1024, 1024, OnAssetPath, OffAssetPath, FloorFeetAssetPath, RoomMetadataPath);
            BakeTier(
                Path.Combine(projectRoot, "SourceTextures", "RoomReflectionsHigh"), "Assets/Generated/RoomReflectionsHigh",
                2048, 4096, HighOnAssetPath, HighOffAssetPath, HighFloorFeetAssetPath, HighRoomMetadataPath);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            string outputDirectory = Path.Combine(repositoryRoot, "ChromaGLS", "Settings");
            Directory.CreateDirectory(outputDirectory);
            AssetBundleBuild build = new AssetBundleBuild
            {
                assetBundleName = "ferrofluid-reflections-windows.bundle",
                assetNames = new[]
                {
                    OnAssetPath,
                    OffAssetPath,
                    FloorFeetAssetPath,
                    RoomMetadataPath,
                    HighOnAssetPath,
                    HighOffAssetPath,
                    HighFloorFeetAssetPath,
                    HighRoomMetadataPath,
                },
            };
            AssetBundleManifest manifest = BuildPipeline.BuildAssetBundles(
                outputDirectory,
                new[] { build },
                BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode,
                BuildTarget.StandaloneWindows64);
            string outputPath = Path.Combine(outputDirectory, build.assetBundleName);
            if (manifest == null || !File.Exists(outputPath))
            {
                throw new InvalidOperationException($"Main-menu reflection maps AssetBundle was not produced at {outputPath}.");
            }

            DeleteIfPresent(outputPath + ".manifest");
            string rootManifestPath = Path.Combine(outputDirectory, new DirectoryInfo(outputDirectory).Name);
            DeleteIfPresent(rootManifestPath);
            DeleteIfPresent(rootManifestPath + ".manifest");
            Debug.Log($"Built ChromaGLS main-menu reflection maps bundle: {outputPath} ({new FileInfo(outputPath).Length} bytes)");
            // GameCI validates this exact stdout marker even when Unity exits successfully after a custom build method.
            Console.WriteLine("Build succeeded!");
        }

        private static void DeleteIfPresent(string path)
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }

        private static void BakeTier(
            string sourceDirectory,
            string importDirectory,
            int roomSize,
            int floorSize,
            string onAssetPath,
            string offAssetPath,
            string floorAssetPath,
            string metadataPath)
        {
            Directory.CreateDirectory(importDirectory);
            Bake(sourceDirectory, importDirectory, "on", onAssetPath, roomSize);
            Bake(sourceDirectory, importDirectory, "off", offAssetPath, roomSize);
            BakeFloor(sourceDirectory, importDirectory, floorAssetPath, floorSize);
            File.Copy(
                Path.Combine(sourceDirectory, "capture-metadata.json"),
                Path.GetFullPath(Path.Combine(Application.dataPath, "..", metadataPath)),
                overwrite: true);
            AssetDatabase.ImportAsset(metadataPath, ImportAssetOptions.ForceUpdate);
        }

        private static Texture2D ImportFace(string sourceDirectory, string importDirectory, string fileName, int size)
        {
            string sourcePath = Path.Combine(sourceDirectory, fileName);
            if (!File.Exists(sourcePath))
                throw new InvalidOperationException($"Required capture source missing at {sourcePath}; run the NativeMenuReflectionCapture helper first.");

            string importPath = $"{importDirectory}/{fileName}";
            File.Copy(
                sourcePath,
                Path.GetFullPath(Path.Combine(Application.dataPath, "..", importPath)),
                overwrite: true);
            AssetDatabase.ImportAsset(importPath, ImportAssetOptions.ForceUpdate);
            TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(importPath);
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = false;
            importer.isReadable = true;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.mipmapEnabled = false;
            importer.maxTextureSize = size;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            TextureImporterPlatformSettings standalone = importer.GetPlatformTextureSettings("Standalone");
            standalone.format = TextureImporterFormat.RGBAHalf;
            standalone.overridden = true;
            standalone.maxTextureSize = size;
            importer.SetPlatformTextureSettings(standalone);
            importer.SaveAndReimport();

            Texture2D source = AssetDatabase.LoadAssetAtPath<Texture2D>(importPath);
            if (source == null || source.width != size || source.height != size)
                throw new InvalidOperationException($"Capture source {importPath} must import as {size}x{size}, got {(source == null ? "missing" : source.width + "x" + source.height)}.");

            return source;
        }

        private static void BakeFloor(string sourceDirectory, string importDirectory, string assetPath, int size)
        {
            Texture2D source = ImportFace(sourceDirectory, importDirectory, "floor-feet.exr", size);
            Texture2D baked = new(size, size, TextureFormat.RGB9e5Float, true, true)
            {
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp,
                anisoLevel = 0,
                mipMapBias = 0f,
            };
            baked.SetPixels(source.GetPixels());
            baked.Apply(updateMipmaps: true, makeNoLongerReadable: true);
            Texture2D existing = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            if (existing != null)
            {
                EditorUtility.CopySerialized(baked, existing);
                Object.DestroyImmediate(baked);
            }
            else
            {
                AssetDatabase.CreateAsset(baked, assetPath);
            }
        }

        private static void Bake(string sourceDirectory, string importDirectory, string state, string assetPath, int size)
        {
            Cubemap cube = new(size, TextureFormat.RGB9e5Float, true)
            {
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp,
                // Narrow sign lettering minifies along one axis at grazing angles, so the
                // footprint needs anisotropic filtering independent of the trilinear base.
                anisoLevel = 16,
                mipMapBias = 0f,
            };
            for (int face = 0; face < 6; face++)
            {
                Texture2D source = ImportFace(sourceDirectory, importDirectory, $"{state}-{face}-{FaceNames[face]}.exr", size);
                // Raw camera ReadPixels rows are bottom-up; Unity cubemap faces need them
                // flipped, matching the capture tool's -cubemap.exr variants.
                Color[] pixels = source.GetPixels();
                for (int y = 0; y < size / 2; y++)
                {
                    int rowStart = y * size;
                    int mirroredRowStart = (size - 1 - y) * size;
                    for (int x = 0; x < size; x++)
                    {
                        Color top = pixels[rowStart + x];
                        pixels[rowStart + x] = pixels[mirroredRowStart + x];
                        pixels[mirroredRowStart + x] = top;
                    }
                }

                cube.SetPixels(pixels, (CubemapFace)face, 0);
            }

            cube.Apply(updateMipmaps: true, makeNoLongerReadable: true);
            Cubemap existing = AssetDatabase.LoadAssetAtPath<Cubemap>(assetPath);
            if (existing != null)
            {
                EditorUtility.CopySerialized(cube, existing);
                Object.DestroyImmediate(cube);
            }
            else
            {
                AssetDatabase.CreateAsset(cube, assetPath);
            }
        }
    }
}

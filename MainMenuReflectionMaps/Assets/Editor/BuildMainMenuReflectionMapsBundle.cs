using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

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
        private const string HighRoomMetadataPath = "Assets/Generated/room-reflections-high.json";
        private const string UltraOnAssetPath = "Assets/Generated/room-reflections-ultra-on.cubemap";
        private const string UltraOffAssetPath = "Assets/Generated/room-reflections-ultra-off.cubemap";
        private const string UltraRoomMetadataPath = "Assets/Generated/room-reflections-ultra.json";
        private const int LowRoomSize = 512;
        private const int HighRoomSize = 1024;
        private const int UltraRoomSize = 2048;
        private const int FloorSize = 512;
        private const int FloorMarginTexels = 4;
        private const float FloorCoverageMeters = 4f;
        private const float FloorNonZeroThreshold = 0.0001f;
        private static readonly string[] FaceNames = { "positiveX", "negativeX", "positiveY", "negativeY", "positiveZ", "negativeZ" };

        public static void BuildWindows()
        {
            if (PlayerSettings.colorSpace != ColorSpace.Linear)
                throw new InvalidOperationException("Build the main-menu reflection maps in Linear color space to preserve the captured HDR radiance used by Beat Saber.");

            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string repositoryRoot = Directory.GetParent(projectRoot).FullName;
            Directory.CreateDirectory(Path.Combine(projectRoot, GeneratedAssetDirectory));
            string lowSourceDirectory = Path.Combine(projectRoot, "SourceTextures", "RoomReflections");
            string highSourceDirectory = Path.Combine(projectRoot, "SourceTextures", "RoomReflectionsHigh");
            FloorBakeInfo floorBake = BakeSharedFloor(highSourceDirectory, "Assets/Generated/RoomReflectionsHigh", FloorFeetAssetPath, FloorSize);
            BakeRoomTier(lowSourceDirectory, "Assets/Generated/RoomReflections", LowRoomSize, OnAssetPath, OffAssetPath);
            BakeRoomTier(highSourceDirectory, "Assets/Generated/RoomReflectionsHigh", HighRoomSize, HighOnAssetPath, HighOffAssetPath);
            BakeRoomTier(highSourceDirectory, "Assets/Generated/RoomReflectionsHigh", UltraRoomSize, UltraOnAssetPath, UltraOffAssetPath);
            WriteMetadata(lowSourceDirectory, RoomMetadataPath, LowRoomSize, floorBake);
            WriteMetadata(highSourceDirectory, HighRoomMetadataPath, HighRoomSize, floorBake);
            WriteMetadata(highSourceDirectory, UltraRoomMetadataPath, UltraRoomSize, floorBake);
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
                    HighRoomMetadataPath,
                    UltraOnAssetPath,
                    UltraOffAssetPath,
                    UltraRoomMetadataPath,
                },
            };
            AssetBundleManifest manifest = BuildPipeline.BuildAssetBundles(
                outputDirectory,
                new[] { build },
                BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode,
                BuildTarget.StandaloneWindows64);
            string outputPath = Path.Combine(outputDirectory, build.assetBundleName);
            if (manifest == null || !File.Exists(outputPath))
                throw new InvalidOperationException($"Main-menu reflection maps AssetBundle was not produced at {outputPath}.");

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
                File.Delete(path);
        }

        private static void BakeRoomTier(
            string sourceDirectory,
            string importDirectory,
            int roomSize,
            string onAssetPath,
            string offAssetPath)
        {
            Directory.CreateDirectory(Path.GetFullPath(Path.Combine(Application.dataPath, "..", importDirectory)));
            BakeRoom(sourceDirectory, importDirectory, "on", onAssetPath, roomSize);
            BakeRoom(sourceDirectory, importDirectory, "off", offAssetPath, roomSize);
        }

        private static Texture2D ImportFace(string sourceDirectory, string importDirectory, string fileName)
        {
            string sourcePath = Path.Combine(sourceDirectory, fileName);
            if (!File.Exists(sourcePath))
                throw new InvalidOperationException($"Required capture source missing at {sourcePath}; run the NativeMenuReflectionCapture helper first.");

            string importPath = $"{importDirectory}/{fileName}";
            string destinationPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", importPath));
            Directory.CreateDirectory(Path.GetDirectoryName(destinationPath));
            File.Copy(
                sourcePath,
                destinationPath,
                overwrite: true);
            AssetDatabase.ImportAsset(importPath, ImportAssetOptions.ForceUpdate);
            TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(importPath);
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = false;
            importer.isReadable = true;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.mipmapEnabled = false;
            importer.maxTextureSize = 8192;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            TextureImporterPlatformSettings standalone = importer.GetPlatformTextureSettings("Standalone");
            standalone.format = TextureImporterFormat.RGBAHalf;
            standalone.overridden = true;
            standalone.maxTextureSize = 8192;
            importer.SetPlatformTextureSettings(standalone);
            importer.SaveAndReimport();

            Texture2D source = AssetDatabase.LoadAssetAtPath<Texture2D>(importPath);
            if (source == null || source.width != source.height)
                throw new InvalidOperationException($"Capture source {importPath} must import as a square texture, got {(source == null ? "missing" : source.width + "x" + source.height)}.");

            return source;
        }

        private static FloorBakeInfo BakeSharedFloor(string sourceDirectory, string importDirectory, string assetPath, int outputSize)
        {
            Texture2D source = ImportFace(sourceDirectory, importDirectory, "floor-feet.exr");
            Color[] sourcePixels = source.GetPixels();
            int sourceSize = source.width;
            if (!TryMeasureFloorBounds(sourcePixels, sourceSize, out int minPixelX, out int maxPixelX, out int minPixelZ, out int maxPixelZ))
                throw new InvalidOperationException("The high-resolution floor-feet capture contains no non-zero pixels above the bake threshold.");

            float metersPerTexel = FloorCoverageMeters / sourceSize;
            float minimumX = -2f + (minPixelX * metersPerTexel);
            float maximumX = -2f + ((maxPixelX + 1) * metersPerTexel);
            float minimumZ = -2f + (minPixelZ * metersPerTexel);
            float maximumZ = -2f + ((maxPixelZ + 1) * metersPerTexel);
            float requiredHalfExtent = Mathf.Max(
                Mathf.Abs(minimumX),
                Mathf.Abs(maximumX),
                Mathf.Abs(minimumZ),
                Mathf.Abs(maximumZ));
            int texelsPerMeter = Mathf.RoundToInt(sourceSize / FloorCoverageMeters);
            int downsampleFactor = 1;
            float cropHalfExtent;
            float marginTexels;
            while (true)
            {
                int cropSourceWidth = outputSize * downsampleFactor;
                if (cropSourceWidth > sourceSize)
                    throw new InvalidOperationException($"The floor-feet content requires more than the captured +/-2 m area once a {FloorMarginTexels}-texel black margin is included.");

                cropHalfExtent = cropSourceWidth / (2f * texelsPerMeter);
                marginTexels = (cropHalfExtent - requiredHalfExtent) / ((2f * cropHalfExtent) / outputSize);
                if (marginTexels >= FloorMarginTexels)
                    break;
                downsampleFactor++;
            }

            int cropWidth = outputSize * downsampleFactor;
            int cropStart = (sourceSize - cropWidth) / 2;
            if (cropStart < 0 || cropStart + cropWidth > sourceSize)
                throw new InvalidOperationException($"Floor crop {cropWidth} does not fit inside the {sourceSize} source capture.");

            Color[] cropped = new Color[cropWidth * cropWidth];
            for (int y = 0; y < cropWidth; y++)
            {
                Array.Copy(
                    sourcePixels,
                    ((cropStart + y) * sourceSize) + cropStart,
                    cropped,
                    y * cropWidth,
                    cropWidth);
            }

            Color[] outputPixels = BoxDownsample(cropped, cropWidth, downsampleFactor, outputSize);
            ValidateFloorMargin(outputPixels, outputSize);
            Texture2D baked = new(outputSize, outputSize, TextureFormat.RGB9e5Float, true, true)
            {
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp,
                anisoLevel = 0,
                mipMapBias = 0f,
            };
            baked.SetPixels(outputPixels);
            baked.Apply(updateMipmaps: true, makeNoLongerReadable: true);
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath) != null)
                AssetDatabase.DeleteAsset(assetPath);
            AssetDatabase.CreateAsset(baked, assetPath);

            Debug.Log(string.Format(
                CultureInfo.InvariantCulture,
                "Floor-feet crop: non-zero pixels x=[{0},{1}] z=[{2},{3}], meters x=[{4:F6},{5:F6}] z=[{6:F6},{7:F6}]; crop +/-{8:F6} m, source start {9}, source width {10}, output {11}x{11}, box factor {12}, black margin {13:F2} texels.",
                minPixelX,
                maxPixelX,
                minPixelZ,
                maxPixelZ,
                minimumX,
                maximumX,
                minimumZ,
                maximumZ,
                cropHalfExtent,
                cropStart,
                cropWidth,
                outputSize,
                downsampleFactor,
                marginTexels));
            return new FloorBakeInfo(-cropHalfExtent, 1f / (2f * cropHalfExtent));
        }

        private static bool TryMeasureFloorBounds(
            Color[] pixels,
            int size,
            out int minPixelX,
            out int maxPixelX,
            out int minPixelZ,
            out int maxPixelZ)
        {
            minPixelX = size;
            minPixelZ = size;
            maxPixelX = -1;
            maxPixelZ = -1;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Color pixel = pixels[(y * size) + x];
                    if (pixel.maxColorComponent <= FloorNonZeroThreshold)
                        continue;
                    minPixelX = Mathf.Min(minPixelX, x);
                    maxPixelX = Mathf.Max(maxPixelX, x);
                    minPixelZ = Mathf.Min(minPixelZ, y);
                    maxPixelZ = Mathf.Max(maxPixelZ, y);
                }
            }

            return maxPixelX >= 0;
        }

        private static void ValidateFloorMargin(Color[] pixels, int size)
        {
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    if (x >= FloorMarginTexels && x < size - FloorMarginTexels && y >= FloorMarginTexels && y < size - FloorMarginTexels)
                        continue;
                    if (pixels[(y * size) + x].maxColorComponent > FloorNonZeroThreshold)
                        throw new InvalidOperationException($"The cropped floor-feet bake bleeds non-zero content into the outer {FloorMarginTexels} texels at {x}/{y}.");
                }
            }
        }

        private static Color[] BoxDownsample(Color[] source, int sourceWidth, int factor, int outputWidth)
        {
            if (factor < 1 || sourceWidth != outputWidth * factor)
                throw new InvalidOperationException($"Cannot box-downsample {sourceWidth} to {outputWidth} with factor {factor}.");

            var output = new Color[outputWidth * outputWidth];
            float scale = 1f / (factor * factor);
            for (int y = 0; y < outputWidth; y++)
            {
                for (int x = 0; x < outputWidth; x++)
                {
                    Color sum = new(0f, 0f, 0f, 0f);
                    for (int dy = 0; dy < factor; dy++)
                    {
                        for (int dx = 0; dx < factor; dx++)
                            sum += source[(((y * factor) + dy) * sourceWidth) + (x * factor) + dx];
                    }

                    output[(y * outputWidth) + x] = sum * scale;
                }
            }

            return output;
        }

        private static void WriteMetadata(string sourceDirectory, string metadataPath, int roomSize, FloorBakeInfo floorBake)
        {
            string sourcePath = Path.Combine(sourceDirectory, "capture-metadata.json");
            string metadata = File.ReadAllText(sourcePath);
            metadata = ReplaceFirstJsonNumber(metadata, "faceSize", roomSize.ToString(CultureInfo.InvariantCulture));
            metadata = ReplaceFloorReflectionNumbers(metadata, floorBake);
            string destination = Path.GetFullPath(Path.Combine(Application.dataPath, "..", metadataPath));
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            File.WriteAllText(destination, metadata);
            AssetDatabase.ImportAsset(metadataPath, ImportAssetOptions.ForceUpdate);
        }

        private static string ReplaceFloorReflectionNumbers(string metadata, FloorBakeInfo floorBake)
        {
            const string Key = "\"floorReflection\"";
            int keyIndex = metadata.IndexOf(Key, StringComparison.Ordinal);
            if (keyIndex < 0)
                throw new InvalidOperationException("capture-metadata.json lacks the floorReflection object.");
            int openIndex = metadata.IndexOf('{', keyIndex);
            int depth = 0;
            bool inString = false;
            bool escaped = false;
            int endIndex = -1;
            for (int index = openIndex; index < metadata.Length; index++)
            {
                char value = metadata[index];
                if (inString)
                {
                    if (escaped)
                        escaped = false;
                    else if (value == '\\')
                        escaped = true;
                    else if (value == '"')
                        inString = false;
                    continue;
                }

                if (value == '"')
                {
                    inString = true;
                }
                else if (value == '{')
                {
                    depth++;
                }
                else if (value == '}')
                {
                    depth--;
                    if (depth == 0)
                    {
                        endIndex = index;
                        break;
                    }
                }
            }

            if (endIndex < 0)
                throw new InvalidOperationException("capture-metadata.json has an unterminated floorReflection object.");

            string block = metadata.Substring(openIndex, endIndex - openIndex + 1);
            block = ReplaceJsonNumber(block, "minimumX", FormatFloat(floorBake.MinimumX));
            block = ReplaceJsonNumber(block, "minimumZ", FormatFloat(floorBake.MinimumX));
            block = ReplaceJsonNumber(block, "inverseWidth", FormatFloat(floorBake.InverseWidth));
            block = ReplaceJsonNumber(block, "inverseDepth", FormatFloat(floorBake.InverseWidth));
            block = ReplaceJsonNumber(block, "width", FloorSize.ToString(CultureInfo.InvariantCulture));
            block = ReplaceJsonNumber(block, "height", FloorSize.ToString(CultureInfo.InvariantCulture));
            return metadata.Substring(0, openIndex) + block + metadata.Substring(endIndex + 1);
        }

        private static string ReplaceFirstJsonNumber(string json, string key, string value)
        {
            string pattern = "\\\"" + Regex.Escape(key) + "\\\"\\s*:\\s*-?\\d+(?:\\.\\d+)?";
            Match match = Regex.Match(json, pattern, RegexOptions.None, TimeSpan.FromSeconds(1));
            if (!match.Success)
                throw new InvalidOperationException($"capture-metadata.json lacks numeric {key}.");
            int colon = match.Value.IndexOf(':');
            string replacement = match.Value.Substring(0, colon + 1) + " " + value;
            return json.Substring(0, match.Index) + replacement + json.Substring(match.Index + match.Length);
        }

        private static string ReplaceJsonNumber(string json, string key, string value)
        {
            string pattern = "\\\"" + Regex.Escape(key) + "\\\"\\s*:\\s*-?\\d+(?:\\.\\d+)?";
            return Regex.Replace(json, pattern, match =>
            {
                int colon = match.Value.IndexOf(':');
                return match.Value.Substring(0, colon + 1) + " " + value;
            }, RegexOptions.None, TimeSpan.FromSeconds(1));
        }

        private static string FormatFloat(float value)
            => value.ToString("0.########", CultureInfo.InvariantCulture);

        private static void BakeRoom(string sourceDirectory, string importDirectory, string state, string assetPath, int size)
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
                Texture2D source = ImportFace(sourceDirectory, importDirectory, $"{state}-{face}-{FaceNames[face]}.exr");
                int factor = source.width / size;
                if (source.width != source.height || factor < 1 || source.width != size * factor)
                    throw new InvalidOperationException($"Capture source {source.name} must be square and an integer multiple of the baked room size: size={size}, got {source.width}x{source.height}.");

                Color[] pixels = factor == 1 ? source.GetPixels() : BoxDownsample(source.GetPixels(), source.width, factor, size);
                // Raw camera ReadPixels rows are bottom-up; Unity cubemap faces need them
                // flipped, matching the capture tool's -cubemap.exr variants.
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
            if (AssetDatabase.LoadAssetAtPath<Cubemap>(assetPath) != null)
                AssetDatabase.DeleteAsset(assetPath);
            AssetDatabase.CreateAsset(cube, assetPath);
        }

        private sealed class FloorBakeInfo
        {
            internal FloorBakeInfo(float minimumX, float inverseWidth)
            {
                MinimumX = minimumX;
                InverseWidth = inverseWidth;
            }

            internal float MinimumX { get; }
            internal float InverseWidth { get; }
        }
    }
}

using System;
using System.Globalization;
using JetBrains.Annotations;
using Newtonsoft.Json.Linq;

namespace ChromaGLS.Settings
{
    /// <summary>Content-addressed descriptor for the optional ferrofluid reflection map pack published separately from the core plugin.</summary>
    [UsedImplicitly]
    internal sealed class FerrofluidReflectionPackManifest
    {
        internal const string SupportedSchemaVersion = "1.0.1";
        internal const string InstalledDescriptorFileName = "installed-reflection-pack.json";
        internal const string ReleaseDescriptorAssetName = "ferrofluid-reflections-pack.json";
        internal const string AssetNamePrefix = "ChromaGLS-Ferrofluid-Reflections-";
        internal const string AssetNameSuffix = ".bundle";
        internal const string SchemaVersionKey = "schemaVersion";
        internal const string VersionKey = "version";
        internal const string AssetNameKey = "assetName";
        internal const string Sha256Key = "sha256";
        internal const string ByteLengthKey = "byteLength";
        internal const string DownloadUrlKey = "downloadUrl";
        internal const string LocalBuildKey = "localBuild";

        private FerrofluidReflectionPackManifest(string version, string assetName, string sha256, long byteLength, string downloadUrl, bool isLocalBuild)
        {
            Version = version;
            AssetName = assetName;
            Sha256 = sha256;
            ByteLength = byteLength;
            DownloadUrl = downloadUrl;
            IsLocalBuild = isLocalBuild;
        }

        internal string Version { get; }

        internal string AssetName { get; }

        internal string Sha256 { get; }

        internal long ByteLength { get; }

        internal string DownloadUrl { get; }

        internal bool IsLocalBuild { get; }

        internal bool CanDownload => DownloadUrl.Length != 0;

        internal static bool TryParseVersion(string? value, out Version? parsed)
        {
            parsed = null;
            if (string.IsNullOrEmpty(value))
                return false;
            string[] parts = value!.Split('.');
            if (parts.Length != 3)
                return false;
            int[] numbers = new int[3];
            for (int index = 0; index < parts.Length; index++)
            {
                string part = parts[index];
                if (part.Length == 0
                    || (part.Length > 1 && part[0] == '0')
                    || !int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out numbers[index]))
                {
                    return false;
                }
            }

            parsed = new Version(numbers[0], numbers[1], numbers[2]);
            return true;
        }

        internal static int CompareVersions(string left, string right)
        {
            TryParseVersion(left, out Version? leftVersion);
            TryParseVersion(right, out Version? rightVersion);
            if (leftVersion == null || rightVersion == null)
                return 0;
            return leftVersion.CompareTo(rightVersion);
        }

        internal static bool TryParse(string json, out FerrofluidReflectionPackManifest? manifest, bool requireDownloadUrl = false)
        {
            manifest = null;
            try
            {
                JObject root = JObject.Parse(json);
                JToken? schemaToken = root[SchemaVersionKey];
                JToken? versionToken = root[VersionKey];
                JToken? assetNameToken = root[AssetNameKey];
                JToken? shaToken = root[Sha256Key];
                JToken? byteLengthToken = root[ByteLengthKey];
                JToken? downloadUrlToken = root[DownloadUrlKey];
                JToken? localBuildToken = root[LocalBuildKey];
                if (schemaToken?.Type != JTokenType.String
                    || schemaToken.Value<string>() != SupportedSchemaVersion
                    || versionToken?.Type != JTokenType.String
                    || !TryParseVersion(versionToken.Value<string>(), out _)
                    || byteLengthToken?.Type != JTokenType.Integer
                    || byteLengthToken.Value<long>() <= 0
                    || shaToken?.Type != JTokenType.String
                    || shaToken.Value<string>() is not { Length: 64 } rawSha256
                    || !IsHex(rawSha256)
                    || downloadUrlToken?.Type != JTokenType.String
                    || downloadUrlToken.Value<string>() is not { } downloadUrl
                    || (requireDownloadUrl && downloadUrl.Length == 0)
                    || (downloadUrl.Length != 0 && !IsHttpsUrl(downloadUrl))
                    || assetNameToken?.Type != JTokenType.String)
                {
                    return false;
                }

                string sha256 = rawSha256.ToLowerInvariant();
                string? assetName = assetNameToken.Value<string>();
                if (assetName != AssetNamePrefix + sha256 + AssetNameSuffix)
                    return false;
                bool isLocalBuild = false;
                if (localBuildToken != null)
                {
                    if (localBuildToken.Type != JTokenType.Boolean)
                        return false;
                    isLocalBuild = localBuildToken.Value<bool>();
                }

                manifest = new FerrofluidReflectionPackManifest(versionToken.Value<string>()!, assetName!, sha256, byteLengthToken.Value<long>(), downloadUrl, isLocalBuild);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        internal string ToJson()
        {
            JObject root = new()
            {
                [SchemaVersionKey] = SupportedSchemaVersion,
                [VersionKey] = Version,
                [AssetNameKey] = AssetName,
                [Sha256Key] = Sha256,
                [ByteLengthKey] = ByteLength,
                [DownloadUrlKey] = DownloadUrl,
                [LocalBuildKey] = IsLocalBuild,
            };
            return root.ToString();
        }

        internal FerrofluidReflectionPackManifest WithLocalBuild(bool isLocalBuild) =>
            new(Version, AssetName, Sha256, ByteLength, DownloadUrl, isLocalBuild);

        internal static bool IsUpdateAvailable(FerrofluidReflectionPackManifest installed, FerrofluidReflectionPackManifest remote) =>
            CompareVersions(remote.Version, installed.Version) > 0
            || (installed.IsLocalBuild && !string.Equals(remote.Sha256, installed.Sha256, StringComparison.OrdinalIgnoreCase));

        private static bool IsHttpsUrl(string value) =>
            Uri.TryCreate(value, UriKind.Absolute, out Uri? uri) && uri.Scheme == Uri.UriSchemeHttps;

        private static bool IsHex(string value)
        {
            foreach (char character in value)
            {
                if (!Uri.IsHexDigit(character))
                    return false;
            }

            return true;
        }
    }
}

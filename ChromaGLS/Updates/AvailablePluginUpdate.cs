using System;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace ChromaGLS.Updates
{
    /// <summary>
    /// Represents a GitHub release that qualifies for the ChromaGLS update banner.
    /// Validates release metadata, plugin versions, and published Beat Saber ZIP targets against the installed versions, including the Debug override.
    /// </summary>
    internal sealed class AvailablePluginUpdate
    {
        private const string TagNameKey = "tag_name";
        private const string ReleaseUrlKey = "html_url";
        private const string DraftKey = "draft";
        private const string PrereleaseKey = "prerelease";
        private const string AssetsKey = "assets";
        private const string BodyKey = "body";
        private const string AssetNameKey = "name";
        private const string AssetDigestKey = "digest";
        private const string ReleasePagePrefix = "https://github.com/EklipZgit/BeatSaberChromaGLS/releases/tag/";
        private const string ReleaseDownloadPrefix = "https://github.com/EklipZgit/BeatSaberChromaGLS/releases/download/";

        private static readonly Regex ReleaseTag = new(@"^v?(?:\d{4}-\d{2}-\d{2}-)?(?<version>\d+\.\d+\.\d+)$");
        private static readonly Regex GameArchiveName = new(@"^ChromaGLS-.+-bs(?<version>\d+\.\d+\.\d+)(?:-[0-9a-fA-F]+)?\.zip$");
        private static readonly Regex VersionPrefix = new(@"^(?<version>\d+\.\d+\.\d+)(?<prerelease>-[0-9A-Za-z.-]+)?(?:[+_].*)?$");
        private static readonly Regex GameVersionPrefix = new(@"\A(?<version>\d+\.\d+\.\d+)(?:[.+_-][0-9A-Za-z.+_-]+)?\z");
        private static readonly Regex DownloadAssetName = new(@"\A[A-Za-z0-9.+_-]+\z");

        private AvailablePluginUpdate(
            string installedVersion,
            string version,
            string releaseUrl,
            string patchNotes,
            Uri? downloadUri,
            string? downloadDigest)
        {
            InstalledVersion = installedVersion;
            Version = version;
            ReleaseUrl = releaseUrl;
            PatchNotes = patchNotes;
            DownloadUri = downloadUri;
            DownloadDigest = downloadDigest;
        }

        public string InstalledVersion { get; }

        public string Version { get; }

        public string ReleaseUrl { get; }

        public string PatchNotes { get; }

        public Uri? DownloadUri { get; }

        public string? DownloadDigest { get; }

        public static AvailablePluginUpdate? Evaluate(
            JObject release,
            string installedVersion,
            string gameVersion,
            bool debugBuild)
        {
            if (release.Value<bool>(DraftKey) || release.Value<bool>(PrereleaseKey))
                return null;

            string releaseUrl = release.Value<string>(ReleaseUrlKey) ?? string.Empty;
            string rawBody = release.Value<string>(BodyKey) ?? string.Empty;
            string patchNotes = rawBody.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
            string tagName = release.Value<string>(TagNameKey) ?? string.Empty;
            Match tag = ReleaseTag.Match(tagName);
            Match installed = VersionPrefix.Match(installedVersion);
            Match game = GameVersionPrefix.Match(gameVersion);
            if (!tag.Success || !installed.Success || !game.Success ||
                !releaseUrl.StartsWith(ReleasePagePrefix, StringComparison.Ordinal))
            {
                return null;
            }

            if (!System.Version.TryParse(tag.Groups["version"].Value, out System.Version latestVersion) ||
                !System.Version.TryParse(installed.Groups["version"].Value, out System.Version currentVersion) ||
                !System.Version.TryParse(game.Groups["version"].Value, out System.Version currentGameVersion))
            {
                return null;
            }

            int comparison = latestVersion.CompareTo(currentVersion);
            if (!debugBuild && (comparison < 0 || (comparison == 0 && !installed.Groups["prerelease"].Success)))
                return null;

            System.Version? oldestGameVersion = null;
            Uri? downloadUri = null;
            string? downloadDigest = null;
            System.Version? downloadGameVersion = null;
            string archivePrefix = $"ChromaGLS-{tag.Groups["version"].Value}";
            if (release[AssetsKey] is JArray assets)
            {
                // Release ZIPs identify the game targets. Source archives and release prose do not establish compatibility.
                foreach (JToken asset in assets)
                {
                    string assetName = asset.Value<string>(AssetNameKey) ?? string.Empty;
                    Match archive = GameArchiveName.Match(assetName);
                    if (!archive.Success || !System.Version.TryParse(archive.Groups["version"].Value, out System.Version assetGameVersion))
                        continue;

                    if (oldestGameVersion == null || assetGameVersion < oldestGameVersion)
                        oldestGameVersion = assetGameVersion;

                    // Some releases intentionally share an archive across game versions.
                    if (comparison >= 0
                        && assetGameVersion <= currentGameVersion
                        && (downloadGameVersion == null || assetGameVersion > downloadGameVersion)
                        && (assetName.StartsWith(archivePrefix + "+", StringComparison.Ordinal)
                            || assetName.StartsWith(archivePrefix + "-bs", StringComparison.Ordinal))
                        && DownloadAssetName.IsMatch(assetName))
                    {
                        downloadUri = new Uri(ReleaseDownloadPrefix + Uri.EscapeDataString(tagName) + "/" + Uri.EscapeDataString(assetName));
                        downloadDigest = asset.Value<string>(AssetDigestKey);
                        downloadGameVersion = assetGameVersion;
                    }
                }
            }

            if (oldestGameVersion == null || currentGameVersion < oldestGameVersion)
                return null;

            return new AvailablePluginUpdate(
                installed.Groups["version"].Value + installed.Groups["prerelease"].Value,
                tag.Groups["version"].Value,
                releaseUrl,
                patchNotes,
                downloadUri,
                downloadDigest);
        }
    }
}

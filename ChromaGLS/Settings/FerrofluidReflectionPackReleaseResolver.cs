using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace ChromaGLS.Settings
{
    /// <summary>Discovers the newest compatible standalone reflection-pack release without consulting the plugin's latest release endpoint.</summary>
    internal static class FerrofluidReflectionPackReleaseResolver
    {
        internal const string ReleasesApiUrl = "https://api.github.com/repos/EklipZgit/BeatSaberChromaGLS/releases?per_page=30";
        private const string TagPrefix = "reflections-v";
        private const string UserAgent = "ChromaGLS-ReflectionPack";
        private const string DraftKey = "draft";
        private const string PrereleaseKey = "prerelease";
        private const string TagNameKey = "tag_name";
        private const string AssetsKey = "assets";
        private const string NameKey = "name";
        private const string BrowserDownloadUrlKey = "browser_download_url";
        private const string SizeKey = "size";

        internal static async Task<FerrofluidReflectionPackManifest?> FetchLatestCompatibleAsync(HttpClient client, CancellationToken cancel)
        {
            string releasesJson = await GetStringAsync(client, ReleasesApiUrl, true, cancel).ConfigureAwait(false);
            JArray releases = JArray.Parse(releasesJson);
            List<ReleaseCandidate> candidates = new();
            foreach (JToken releaseToken in releases)
            {
                if (releaseToken is not JObject release
                    || release[DraftKey]?.Value<bool>() == true
                    || release[PrereleaseKey]?.Value<bool>() == true
                    || release[TagNameKey]?.Type != JTokenType.String)
                {
                    continue;
                }

                string tag = release[TagNameKey]!.Value<string>()!;
                if (!tag.StartsWith(TagPrefix, StringComparison.Ordinal))
                    continue;
                string versionString = tag.Substring(TagPrefix.Length);
                if (!FerrofluidReflectionPackManifest.TryParseVersion(versionString, out Version? version) || version == null)
                    continue;
                if (release[AssetsKey] is not JArray assets)
                    continue;
                string? descriptorUrl = null;
                foreach (JToken assetToken in assets)
                {
                    if (assetToken is not JObject asset
                        || asset[NameKey]?.Value<string>() != FerrofluidReflectionPackManifest.ReleaseDescriptorAssetName)
                    {
                        continue;
                    }

                    string? url = asset[BrowserDownloadUrlKey]?.Value<string>();
                    if (IsHttpsUrl(url))
                        descriptorUrl = url;
                    break;
                }

                if (descriptorUrl != null)
                    candidates.Add(new ReleaseCandidate(versionString, version, descriptorUrl, assets));
            }

            candidates.Sort((left, right) => right.ParsedVersion.CompareTo(left.ParsedVersion));
            foreach (ReleaseCandidate candidate in candidates)
            {
                cancel.ThrowIfCancellationRequested();
                string descriptorJson;
                try
                {
                    descriptorJson = await GetStringAsync(client, candidate.DescriptorUrl, false, cancel).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception)
                {
                    continue;
                }

                if (!FerrofluidReflectionPackManifest.TryParse(descriptorJson, out FerrofluidReflectionPackManifest? manifest, requireDownloadUrl: true)
                    || manifest == null
                    || !string.Equals(manifest.Version, candidate.VersionString, StringComparison.Ordinal)
                    || !HasMatchingBundleAsset(candidate.Assets, manifest))
                {
                    continue;
                }

                return manifest;
            }

            return null;
        }

        private static async Task<string> GetStringAsync(HttpClient client, string url, bool acceptGitHubJson, CancellationToken cancel)
        {
            using HttpRequestMessage request = new(HttpMethod.Get, url);
            request.Headers.UserAgent.ParseAdd(UserAgent);
            if (acceptGitHubJson)
                request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using HttpResponseMessage response = await client.SendAsync(request, cancel).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        }

        private static bool HasMatchingBundleAsset(JArray assets, FerrofluidReflectionPackManifest manifest)
        {
            foreach (JToken assetToken in assets)
            {
                if (assetToken is not JObject asset
                    || asset[NameKey]?.Value<string>() != manifest.AssetName
                    || !IsHttpsUrl(asset[BrowserDownloadUrlKey]?.Value<string>()))
                {
                    continue;
                }

                JToken? size = asset[SizeKey];
                if (size != null && (size.Type != JTokenType.Integer || size.Value<long>() != manifest.ByteLength))
                    return false;
                return true;
            }

            return false;
        }

        private static bool IsHttpsUrl(string? value) =>
            value != null && Uri.TryCreate(value, UriKind.Absolute, out Uri? uri) && uri.Scheme == Uri.UriSchemeHttps;

        private sealed class ReleaseCandidate
        {
            internal ReleaseCandidate(string versionString, Version parsedVersion, string descriptorUrl, JArray assets)
            {
                VersionString = versionString;
                ParsedVersion = parsedVersion;
                DescriptorUrl = descriptorUrl;
                Assets = assets;
            }

            internal string VersionString { get; }

            internal Version ParsedVersion { get; }

            internal string DescriptorUrl { get; }

            internal JArray Assets { get; }
        }
    }
}

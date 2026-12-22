using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace ChromaGLS.Updates
{
    internal sealed class PluginUpdateInstaller
    {
        private const string PluginFileName = "ChromaGLS.dll";
        private const string ArchiveEntryName = "Plugins/" + PluginFileName;
        // We're at 4mb right now, even if more Ferro style assets get added I can't imagine getting over 16, at least not within the span of someone running an old version
        private const int MaximumDownloadBytes = 16 * 1024 * 1024;
        private readonly string _gameDirectory;
        private int _downloadedBytes;
        private int _downloadSize;

        internal PluginUpdateInstaller(string gameDirectory)
        {
            _gameDirectory = gameDirectory;
        }

        internal Task<bool>? Installation { get; private set; }

        internal int DownloadedBytes => Volatile.Read(ref _downloadedBytes);

        internal int DownloadSize => Volatile.Read(ref _downloadSize);

        // The menu calls this on Unity's thread. The app-scoped task survives menu recreation.
        internal void Install(AvailablePluginUpdate update)
        {
            if (update.DownloadUri == null || (Installation != null && (!Installation.IsCompleted || Installation.Result)))
                return;

            Volatile.Write(ref _downloadedBytes, 0);
            Volatile.Write(ref _downloadSize, 0);
            Installation = Task.Run(() => DownloadAndStageAsync(update));
        }

        internal static void StageArchive(Stream download, string gameDirectory, string? digest)
        {
            if (!string.IsNullOrEmpty(digest))
            {
                // Security, make sure no MITM shit
                using SHA256 sha256 = SHA256.Create();
                string actual = "sha256:" + BitConverter.ToString(sha256.ComputeHash(download)).Replace("-", string.Empty);
                if (!string.Equals(actual, digest, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The download checksum does not match the GitHub release.");

                download.Position = 0;
            }

            using ZipArchive archive = new(download, ZipArchiveMode.Read, leaveOpen: true);
            ZipArchiveEntry? plugin = null;
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                if (entry.FullName != ArchiveEntryName)
                    continue;

                if (plugin != null)
                    throw new InvalidDataException("The release archive contains more than one ChromaGLS.dll.");

                plugin = entry;
            }

            if (plugin == null || plugin.Length <= 0 || plugin.Length > MaximumDownloadBytes)
                throw new InvalidDataException("The release archive does not contain a valid Plugins/ChromaGLS.dll entry.");

            string ipaDirectory = Path.Combine(gameDirectory, "IPA");
            string pendingPlugins = Path.Combine(ipaDirectory, "Pending", "Plugins");
            Directory.CreateDirectory(ipaDirectory);

            // Make sure nothing's weird
            string temporaryFile = Path.Combine(ipaDirectory, $"ChromaGLS-{Guid.NewGuid():N}.tmp");
            string pendingFile = Path.Combine(pendingPlugins, PluginFileName);
            try
            {
                using (Stream input = plugin.Open())
                using (FileStream output = new(temporaryFile, FileMode.CreateNew))
                {
                    byte[] buffer = new byte[81920];
                    int bytesRead;
                    while ((bytesRead = input.Read(buffer, 0, buffer.Length)) != 0)
                    {
                        if (output.Length + bytesRead > plugin.Length)
                            throw new InvalidDataException("The plugin entry exceeds its declared size.");

                        output.Write(buffer, 0, bytesRead);
                    }

                    if (output.Length != plugin.Length)
                        throw new InvalidDataException("The plugin entry length does not match the release archive.");
                }

                if (AssemblyName.GetAssemblyName(temporaryFile).Name != "ChromaGLS")
                    throw new InvalidDataException("The release archive contains the wrong plugin assembly.");

                // Throw that shit in IPA pending plugins
                Directory.CreateDirectory(pendingPlugins);
                if (File.Exists(pendingFile))
                    File.Replace(temporaryFile, pendingFile, null);
                else
                    File.Move(temporaryFile, pendingFile);
            }
            finally
            {
                File.Delete(temporaryFile);
            }
        }

        private async Task<bool> DownloadAndStageAsync(AvailablePluginUpdate update)
        {
            try
            {
                using HttpClient client = new(new HttpClientHandler { AllowAutoRedirect = false });
                using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(60));
                client.DefaultRequestHeaders.UserAgent.ParseAdd("ChromaGLS-UpdateInstaller");
                using HttpResponseMessage response = await client.GetAsync(update.DownloadUri!, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
                if (response.StatusCode == HttpStatusCode.Redirect)
                {
                    Uri? location = response.Headers.Location;
                    if (location == null || !location.IsAbsoluteUri || location.Scheme != Uri.UriSchemeHttps
                        || (location.Host != "release-assets.githubusercontent.com" && location.Host != "objects.githubusercontent.com"))
                    {
                        throw new InvalidDataException("GitHub returned an unexpected release download location.");
                    }

                    using HttpResponseMessage asset = await client.GetAsync(location, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
                    await StageResponseAsync(asset, update.DownloadDigest, timeout.Token).ConfigureAwait(false);
                }
                else
                {
                    await StageResponseAsync(response, update.DownloadDigest, timeout.Token).ConfigureAwait(false);
                }

                Plugin.Log?.Info($"[ChromaGLS] Version {update.Version} queued in IPA/Pending/Plugins for the next game launch.");
                return true;
            }
            catch (Exception exception)
            {
                Plugin.Log?.Warn($"[ChromaGLS] Could not stage the update from GitHub: {exception.Message}");
                return false;
            }
        }

        private async Task StageResponseAsync(HttpResponseMessage response, string? digest, CancellationToken cancellationToken)
        {
            response.EnsureSuccessStatusCode();
            using Stream source = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            using MemoryStream download = new();
            await ReadDownloadAsync(source, download, response.Content.Headers.ContentLength, cancellationToken).ConfigureAwait(false);
            StageArchive(download, _gameDirectory, digest);
        }

        private async Task ReadDownloadAsync(Stream source, MemoryStream download, long? contentLength, CancellationToken cancellationToken)
        {
            if (contentLength <= 0 || contentLength > MaximumDownloadBytes)
                throw new InvalidDataException("The release archive size is invalid.");

            int total = (int)(contentLength ?? 0);
            Volatile.Write(ref _downloadSize, total);
            byte[] buffer = new byte[81920];
            int received = 0;
            int bytesRead;
            while ((bytesRead = await source.ReadAsync(buffer, 0, buffer.Length, cancellationToken).ConfigureAwait(false)) > 0)
            {
                received += bytesRead;
                if (received > MaximumDownloadBytes || (total != 0 && received > total))
                    throw new InvalidDataException("The download is larger than expected.");

                download.Write(buffer, 0, bytesRead);
                Volatile.Write(ref _downloadedBytes, received);
            }

            if (received == 0 || (total != 0 && received != total))
                throw new InvalidDataException("The download ended before the release archive was complete.");

            Volatile.Write(ref _downloadSize, received);
            download.Position = 0;
        }
    }
}

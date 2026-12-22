using System;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ChromaGLS.Settings
{
    /// <summary>Verifies and installs content-addressed reflection packs on disk. File IO only; no Unity API is referenced so tests can run on plain threads.</summary>
    internal sealed class FerrofluidReflectionPackInstaller
    {
        private const int BufferSize = 65536;
        private const string UserAgent = "ChromaGLS-ReflectionPack";
        private readonly string _installDirectory;
        private readonly HttpClient _client;

        internal FerrofluidReflectionPackInstaller(string installDirectory, HttpClient client)
        {
            _installDirectory = installDirectory;
            _client = client;
            _client.Timeout = TimeSpan.FromSeconds(30);
        }

        internal string InstallDirectory => _installDirectory;

        internal string InstalledDescriptorPath => Path.Combine(_installDirectory, FerrofluidReflectionPackManifest.InstalledDescriptorFileName);

        internal string GetBundlePath(FerrofluidReflectionPackManifest manifest) => Path.Combine(_installDirectory, manifest.AssetName);

        /// <summary>Hashes the installed file once off the Unity main thread; null when absent or invalid.</summary>
        internal async Task<(FerrofluidReflectionPackManifest Manifest, string Path)?> GetInstalledPackAsync(CancellationToken cancel)
        {
            return await Task.Run<(FerrofluidReflectionPackManifest Manifest, string Path)?>(
                () =>
                {
                    try
                    {
                        if (!File.Exists(InstalledDescriptorPath))
                            return null;
                        string json = File.ReadAllText(InstalledDescriptorPath);
                        if (!FerrofluidReflectionPackManifest.TryParse(json, out FerrofluidReflectionPackManifest? manifest, requireDownloadUrl: false) || manifest == null)
                            return null;
                        string bundlePath = GetBundlePath(manifest);
                        if (!File.Exists(bundlePath) || !Verify(bundlePath, manifest))
                            return null;
                        return (manifest, bundlePath);
                    }
                    catch (Exception)
                    {
                        return null;
                    }
                },
                cancel).ConfigureAwait(false);
        }

        internal async Task<string?> DownloadAndInstallAsync(FerrofluidReflectionPackManifest manifest, IProgress<int>? progress, CancellationToken cancel)
        {
            if (!manifest.CanDownload)
                return null;
            Directory.CreateDirectory(_installDirectory);
            string bundlePath = GetBundlePath(manifest);
            string tempPath = bundlePath + ".part-" + Guid.NewGuid().ToString("N");
            int lastPercent = -1;
            try
            {
                using CancellationTokenSource body = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                body.CancelAfter(TimeSpan.FromMinutes(30));
                using HttpRequestMessage request = new(HttpMethod.Get, manifest.DownloadUrl);
                request.Headers.UserAgent.ParseAdd(UserAgent);
                using HttpResponseMessage response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, body.Token).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                long? announced = response.Content.Headers.ContentLength;
                if (announced.HasValue && announced.Value != manifest.ByteLength)
                    return null;

                using SHA256 hasher = SHA256.Create();
                using Stream source = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
                using FileStream target = new(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                byte[] buffer = new byte[BufferSize];
                long written = 0;
                while (true)
                {
                    int read = await source.ReadAsync(buffer, 0, buffer.Length, body.Token).ConfigureAwait(false);
                    if (read == 0)
                        break;
                    written += read;
                    if (written > manifest.ByteLength)
                        return null;
                    hasher.TransformBlock(buffer, 0, read, null, 0);
                    await target.WriteAsync(buffer, 0, read, body.Token).ConfigureAwait(false);
                    int percent = (int)(written * 100 / manifest.ByteLength);
                    if (percent != lastPercent)
                    {
                        lastPercent = percent;
                        progress?.Report(percent);
                    }
                }

                hasher.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                if (written != manifest.ByteLength || !string.Equals(ToHex(hasher.Hash!), manifest.Sha256, StringComparison.OrdinalIgnoreCase))
                    return null;

                body.Token.ThrowIfCancellationRequested();
                target.Close();
                MoveAtomically(tempPath, bundlePath);
                WriteInstalledDescriptor(manifest.WithLocalBuild(false));
                return bundlePath;
            }
            finally
            {
                TryDelete(tempPath);
            }
        }

        internal void TryDeleteSupersededBundle(string? previousPath, string currentPath)
        {
            if (previousPath == null || string.Equals(previousPath, currentPath, StringComparison.OrdinalIgnoreCase))
                return;
            TryDelete(previousPath);
        }

        private void WriteInstalledDescriptor(FerrofluidReflectionPackManifest manifest)
        {
            string tempPath = InstalledDescriptorPath + ".part-" + Guid.NewGuid().ToString("N");
            try
            {
                using (StreamWriter writer = new(tempPath, false, new UTF8Encoding(false)))
                    writer.Write(manifest.ToJson());
                MoveAtomically(tempPath, InstalledDescriptorPath);
            }
            finally
            {
                TryDelete(tempPath);
            }
        }

        private static void MoveAtomically(string tempPath, string targetPath)
        {
            const int maximumAttempts = 5;
            for (int attempt = 0; attempt < maximumAttempts; attempt++)
            {
                try
                {
                    if (File.Exists(targetPath))
                        File.Replace(tempPath, targetPath, null);
                    else
                        File.Move(tempPath, targetPath);
                    return;
                }
                catch (IOException) when (attempt + 1 < maximumAttempts)
                {
                    // Windows virus scanners and search indexers can hold the just-written descriptor open briefly.
                    Thread.Sleep(20 * (attempt + 1));
                }
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch (Exception)
            {
                // Best-effort cleanup of our own unfinished temp files only.
            }
        }

        private static string ToHex(byte[] bytes) => BitConverter.ToString(bytes).Replace("-", string.Empty);

        private static bool Verify(string path, FerrofluidReflectionPackManifest manifest)
        {
            try
            {
                FileInfo info = new(path);
                if (!info.Exists || info.Length != manifest.ByteLength)
                    return false;
                using SHA256 hasher = SHA256.Create();
                using FileStream stream = File.OpenRead(path);
                byte[] hash = hasher.ComputeHash(stream);
                return string.Equals(ToHex(hash), manifest.Sha256, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}

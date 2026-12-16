using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using IPA.Utilities;
using Zenject;

namespace ChromaGLS.Settings
{
    /// <summary>App-lifetime state for the optional ferrofluid reflection map pack: installed-path verification, consent-gated download, decline persistence, and release updates.</summary>
    internal sealed class FerrofluidReflectionPackService : IInitializable, IDisposable
    {
        private readonly Config _config;
        private readonly Action<string?> _pathCallback;
        private readonly HttpClient _client;
        private readonly CancellationTokenSource _lifetime = new();
        private readonly FerrofluidReflectionPackInstaller _installer;
        private string? _installedPath;
        private Task? _initializeTask;
        private Task<FerrofluidReflectionPackManifest?>? _updateCheckTask;
        private Task<bool>? _downloadTask;
        private CancellationTokenSource? _downloadCancel;
        private bool _offerConsumed;
        private bool _updateOfferConsumed;
        private bool _promptAfterInitialize;
        private bool _reflectionsRequested;
        private bool _disposed;
        private int _progress;

        [Inject]
        internal FerrofluidReflectionPackService(Config config)
            : this(config, null, null, null)
        {
#if FERROFLUID_REFLECTION_PACK_UNAVAILABLE
            State = PackState.Unavailable;
#endif
        }

        internal FerrofluidReflectionPackService(Config config, Action<string?>? pathCallback = null, HttpMessageHandler? handler = null, string? installDirectory = null)
        {
            _config = config;
            _pathCallback = pathCallback ?? FerrofluidRoomReflections.SetReflectionPackPath;
            string directory = installDirectory ?? Path.Combine(UnityGame.UserDataPath, "ChromaGLS", "Ferrofluid");
            if (handler != null)
                _client = new HttpClient(handler);
            else
                _client = new HttpClient();
            _installer = new FerrofluidReflectionPackInstaller(directory, _client);
            State = PackState.Checking;
        }

        internal event Action? StatusChanged;

        internal event Action<ReflectionQuality>? QualityChanged;

        internal event Action? DownloadPromptRequested;

        internal enum PackState
        {
            Checking,
            Missing,
            Downloading,
            Ready,
            Failed,
            Unavailable,
        }

        internal PackState State { get; private set; }

        internal FerrofluidReflectionPackManifest? InstalledManifest { get; private set; }

        internal FerrofluidReflectionPackManifest? AvailableUpdate { get; private set; }

        internal FerrofluidReflectionPackManifest? Manifest => AvailableUpdate ?? InstalledManifest;

        internal bool HasInstalledPack => InstalledManifest != null && _installedPath != null;

        internal bool HasUpdateAvailable => HasInstalledPack && AvailableUpdate != null;

        internal bool IsLocalBuildInstalled => InstalledManifest?.IsLocalBuild == true;

        internal bool CanDownload => State != PackState.Unavailable;

        /// <summary>Actionable download or update states only; Checking stays hidden until verification resolves and Unavailable offers nothing.</summary>
        internal bool NeedsDownload => (State is PackState.Missing or PackState.Downloading or PackState.Failed) || HasUpdateAvailable;

        internal int Progress => _progress;

        internal string? LastError { get; private set; }

        public void Dispose()
        {
            _disposed = true;
            FerrofluidRoomReflections.ReflectionsRequested -= NotifyReflectionsRequested;
            _lifetime.Cancel();
            _downloadCancel?.Cancel();
            _lifetime.Dispose();
            _client.Dispose();
        }

        internal void NotifyReflectionsRequested()
        {
            _reflectionsRequested = true;
            Notify();
        }

        internal void NotifyFirstFidgetToyEnabled()
        {
            if (_disposed
                || HasInstalledPack
                || State == PackState.Ready
                || State == PackState.Downloading
                || State == PackState.Unavailable
                || _config.ReflectionsQuality == ReflectionQuality.None)
            {
                return;
            }

            if (State == PackState.Checking)
            {
                _promptAfterInitialize = true;
                InitializeAsync();
                return;
            }

            _offerConsumed = true;
            DownloadPromptRequested?.Invoke();
        }

        void IInitializable.Initialize()
        {
            FerrofluidRoomReflections.ReflectionsRequested += NotifyReflectionsRequested;
            if (FerrofluidRoomReflections.EnvironmentRequested)
                NotifyReflectionsRequested();
            InitializeAsync();
        }

        /// <summary>One-time startup check, cached; never downloads and never uses HTTP when no pack is installed.</summary>
        internal Task InitializeAsync() => _initializeTask ??= RunInitializeAsync();

        /// <summary>Checks the standalone reflection releases only after an installed pack has been verified.</summary>
        internal async Task<FerrofluidReflectionPackManifest?> CheckForUpdateAsync()
        {
            await InitializeAsync();
            if (!HasInstalledPack || State == PackState.Unavailable)
                return null;
            return await (_updateCheckTask ??= FetchAndApplyUpdateAsync());
        }

        /// <summary>One automatic offer per session: renderer actually requested, quality enabled, missing or updatable, and not suppressed by a persisted decline.</summary>
        internal bool TryOfferDownload()
        {
            if (!_reflectionsRequested || _config.ReflectionsQuality == ReflectionQuality.None || !CanDownload)
                return false;
            if (!_offerConsumed
                && !_config.FerrofluidReflectionMapsDeclined
                && State == PackState.Missing)
            {
                _offerConsumed = true;
                return true;
            }

            if (!_updateOfferConsumed
                && State == PackState.Ready
                && HasUpdateAvailable)
            {
                if (!IsLocalBuildInstalled && string.Equals(_config.DeclinedReflectionPackUpdateVersion, AvailableUpdate!.Version, StringComparison.Ordinal))
                    return false;
                _updateOfferConsumed = true;
                return true;
            }

            return false;
        }

        /// <summary>Explicit user consent; concurrent calls share the in-flight task. Ready without an update returns immediately with no HTTP.</summary>
        internal Task<bool> DownloadAsync(IProgress<int>? progress = null, CancellationToken cancel = default)
        {
            if (_downloadTask is { IsCompleted: false })
                return _downloadTask;
            _downloadTask = RunDownloadFlowAsync(progress, cancel);
            return _downloadTask;
        }

        private async Task<bool> RunDownloadFlowAsync(IProgress<int>? progress, CancellationToken cancel)
        {
            await InitializeAsync();
            if (State == PackState.Unavailable)
                return false;
            if (State == PackState.Ready && !HasUpdateAvailable)
                return true;
            bool isUpdate = HasInstalledPack && HasUpdateAvailable;
            if (isUpdate)
                _updateOfferConsumed = true;
            else
                _offerConsumed = true;
            LastError = null;
            State = PackState.Downloading;
            _progress = 0;
            Notify();
            _downloadCancel = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token, cancel);
            try
            {
                return await RunDownloadAsync(isUpdate, progress, _downloadCancel.Token);
            }
            finally
            {
                _downloadCancel.Dispose();
                _downloadCancel = null;
            }
        }

        internal void CancelDownload() => _downloadCancel?.Cancel();

        internal void Decline()
        {
            if (HasInstalledPack)
            {
                _updateOfferConsumed = true;
                LastError = null;
                if (!IsLocalBuildInstalled && AvailableUpdate != null)
                    _config.DeclinedReflectionPackUpdateVersion = AvailableUpdate.Version;
                Notify();
                return;
            }

            _config.FerrofluidReflectionMapsDeclined = true;
            _offerConsumed = true;
            _promptAfterInitialize = false;
            Notify();
        }

        /// <summary>Manual quality selection from the UI; applies immediately and re-opens consent while the optional pack is missing.</summary>
        internal void RequestQuality(ReflectionQuality quality)
        {
            SetQuality(quality);
            if (quality == ReflectionQuality.None || State == PackState.Ready)
            {
                _promptAfterInitialize = false;
                return;
            }

            if (State == PackState.Checking)
            {
                _promptAfterInitialize = true;
                InitializeAsync();
                return;
            }

            DownloadPromptRequested?.Invoke();
        }

        private void SetQuality(ReflectionQuality quality)
        {
            // Any explicit request is a settled user decision even when the value is unchanged.
            _config.ReflectionsQualityInitialized = true;
            if (_config.ReflectionsQuality == quality)
                return;
            _config.ReflectionsQuality = quality;
            QualityChanged?.Invoke(quality);
        }

        private async Task RunInitializeAsync()
        {
            if (State == PackState.Unavailable)
                return;
            try
            {
                (FerrofluidReflectionPackManifest Manifest, string Path)? installed = await _installer.GetInstalledPackAsync(_lifetime.Token);
                if (_disposed || _lifetime.IsCancellationRequested)
                    return;
                if (installed.HasValue)
                {
                    InstalledManifest = installed.Value.Manifest;
                    _installedPath = installed.Value.Path;
                    State = PackState.Ready;
                    _pathCallback(_installedPath);
                    _promptAfterInitialize = false;
                    Notify();
                    if (!_disposed)
                        _updateCheckTask ??= RunStartupUpdateCheckAsync();
                    return;
                }

                if (State == PackState.Checking)
                    State = PackState.Missing;
            }
            catch (OperationCanceledException)
            {
            }

            Notify();
            if (State == PackState.Missing && _promptAfterInitialize && !_disposed)
            {
                _promptAfterInitialize = false;
                _offerConsumed = true;
                DownloadPromptRequested?.Invoke();
            }
        }

        private async Task<FerrofluidReflectionPackManifest?> RunStartupUpdateCheckAsync() =>
            await FetchAndApplyUpdateAsync();

        private async Task<FerrofluidReflectionPackManifest?> FetchAndApplyUpdateAsync()
        {
            FerrofluidReflectionPackManifest? remote;
            try
            {
                remote = await FerrofluidReflectionPackReleaseResolver.FetchLatestCompatibleAsync(_client, _lifetime.Token);
            }
            catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
            {
                return null;
            }
            catch (Exception exception)
            {
                Plugin.Log?.Warn($"[ChromaGLS Ferrofluid] reflection pack update check failed: {exception.Message}");
                return null;
            }

            if (remote != null
                && InstalledManifest != null
                && FerrofluidReflectionPackManifest.IsUpdateAvailable(InstalledManifest, remote))
            {
                AvailableUpdate = remote;
                Notify();
                return remote;
            }

            bool hadUpdate = AvailableUpdate != null;
            AvailableUpdate = null;
            if (hadUpdate)
                Notify();
            return null;
        }

        private async Task<bool> RunDownloadAsync(bool isUpdate, IProgress<int>? progress, CancellationToken cancel)
        {
            // The service always surfaces progress so UI and tests see updates even without a caller IProgress.
            IProgress<int> wrapped = new Progress<int>(percent =>
            {
                if (_disposed)
                    return;
                _progress = percent;
                progress?.Report(percent);
                Notify();
            });
            string? previousPath = _installedPath;
            try
            {
                FerrofluidReflectionPackManifest? target;
                if (isUpdate)
                    target = AvailableUpdate;
                else
                    target = await FerrofluidReflectionPackReleaseResolver.FetchLatestCompatibleAsync(_client, cancel);
                if (target == null)
                    return FinishDownloadFailure(isUpdate, "no compatible reflection pack release was found.", canceled: false);
                string? path = await _installer.DownloadAndInstallAsync(target, wrapped, cancel);
                if (path == null)
                    return FinishDownloadFailure(isUpdate, "download did not match the expected content hash or length.", canceled: false);

                InstalledManifest = target.WithLocalBuild(false);
                _installedPath = path;
                AvailableUpdate = null;
                _config.FerrofluidReflectionMapsDeclined = false;
                _config.DeclinedReflectionPackUpdateVersion = string.Empty;
                State = PackState.Ready;
                if (!_disposed)
                    _pathCallback(path);
                _installer.TryDeleteSupersededBundle(previousPath, path);
                Notify();
                return true;
            }
            catch (OperationCanceledException)
            {
                return FinishDownloadFailure(isUpdate, null, canceled: true);
            }
            catch (Exception exception)
            {
                Plugin.Log?.Warn($"[ChromaGLS Ferrofluid] reflection pack download failed: {exception.Message}");
                return FinishDownloadFailure(isUpdate, exception.Message, canceled: false);
            }
        }

        private bool FinishDownloadFailure(bool isUpdate, string? error, bool canceled)
        {
            if (canceled)
                LastError = null;
            else
                LastError = error;
            if (isUpdate && HasInstalledPack)
            {
                State = PackState.Ready;
                Notify();
                return false;
            }

            State = canceled ? PackState.Missing : PackState.Failed;
            _promptAfterInitialize = false;
            Notify();
            return false;
        }

        private void Notify()
        {
            if (!_disposed)
                StatusChanged?.Invoke();
        }
    }
}

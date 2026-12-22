using System;
using System.Threading.Tasks;

namespace ChromaGLS.Updates
{
    internal sealed class UpdateBannerPresenter : IDisposable
    {
        internal const string ReleasesPageUrl = "https://github.com/EklipZgit/BeatSaberChromaGLS/releases";

        private readonly StartupUpdateCheck _updateCheck;
        private readonly Action<bool> _setVisible;
        private readonly Action<string> _openUrl;
        private readonly Action<bool>? _setPatchNotesVisible;
        private readonly Func<string>? _getIgnoredVersion;
        private readonly Action<string>? _setIgnoredVersion;
        private bool _mainMenuActive;
        private bool _visible;
        private bool _bannerHovered;
        private bool _patchNotesVisible;
        private bool _disposed;

        public UpdateBannerPresenter(
            StartupUpdateCheck updateCheck,
            Action<bool> setVisible,
            Action<string> openUrl,
            Action<bool>? setPatchNotesVisible = null,
            Func<string>? getIgnoredVersion = null,
            Action<string>? setIgnoredVersion = null)
        {
            _updateCheck = updateCheck;
            _setVisible = setVisible;
            _openUrl = openUrl;
            _setPatchNotesVisible = setPatchNotesVisible;
            _getIgnoredVersion = getIgnoredVersion;
            _setIgnoredVersion = setIgnoredVersion;
        }

        internal AvailablePluginUpdate? Update { get; private set; }

        internal string VersionText => Update == null ? string.Empty : $"{Update.InstalledVersion} -> {UpdateVersion}";

        internal string UpdateVersion => Update?.Version ?? string.Empty;

        internal string PatchNotesHeaderText => string.IsNullOrEmpty(UpdateVersion) ? string.Empty : $"ChromaGLS {UpdateVersion} Patch Notes";

        internal string PatchNotesBodyText => Update == null || Update.PatchNotes.Length == 0 ? "No patch notes provided for this release." : Update.PatchNotes;

        internal string InstallTooltip
        {
            get
            {
                if (Update?.DownloadUri is not Uri download)
                    return string.Empty;

                string path = download.AbsolutePath;
                string assetName = Uri.UnescapeDataString(path.Substring(path.LastIndexOf('/') + 1));
                return $"Installs {assetName} to IPA/Pending/Plugins after downloading from GitHub. Requires restarting the game for the new version to take effect.";
            }
        }

        internal bool IsUpdateAvailable => Update != null;

        internal bool IsCurrentUpdateIgnored =>
            IsUpdateAvailable
            && !string.IsNullOrEmpty(UpdateVersion)
            && string.Equals(_getIgnoredVersion?.Invoke(), UpdateVersion, StringComparison.Ordinal);

        internal bool IsDismissedForSession => _updateCheck.IsBannerDismissedForSession;

        public async Task InitializeAsync()
        {
            AvailablePluginUpdate? update = await _updateCheck.CheckOnceAsync();
            if (_disposed)
                return;

            Update = update;
            Refresh();
        }

        internal void SetMainMenuActive(bool active)
        {
            _mainMenuActive = active;
            Refresh();
        }

        internal void IgnoreCurrentVersion()
        {
            if (_disposed || !_mainMenuActive || Update == null)
                return;

            _setIgnoredVersion?.Invoke(UpdateVersion);
            _bannerHovered = false;
            Refresh();
        }

        internal void DismissForSession()
        {
            if (_disposed || !_mainMenuActive || !IsUpdateAvailable)
                return;

            _updateCheck.DismissBannerForSession();
            _bannerHovered = false;
            Refresh();
        }

        internal void SetBannerHovered(bool hovered)
        {
            _bannerHovered = hovered && !_disposed && _visible;
            Refresh();
        }

        internal void OpenReleases()
        {
            if (_disposed || !_mainMenuActive || !IsUpdateAvailable || IsCurrentUpdateIgnored || IsDismissedForSession)
                return;

            _openUrl(ReleasesPageUrl);
        }

        public void Dispose()
        {
            _disposed = true;
            Refresh();
        }

        private void Refresh()
        {
            bool visible = !_disposed && _mainMenuActive && IsUpdateAvailable && !IsCurrentUpdateIgnored && !IsDismissedForSession;
            if (!visible)
                _bannerHovered = false;

            bool patchNotesVisible = visible && _bannerHovered;
            if (patchNotesVisible != _patchNotesVisible)
            {
                _patchNotesVisible = patchNotesVisible;
                _setPatchNotesVisible?.Invoke(patchNotesVisible);
            }

            if (visible == _visible)
                return;

            _visible = visible;
            _setVisible(visible);
        }
    }
}

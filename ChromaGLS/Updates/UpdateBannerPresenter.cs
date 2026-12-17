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
        private string _installedVersion = string.Empty;
        private string _updateVersion = string.Empty;
        private string _patchNotes = string.Empty;
        private bool _mainMenuActive;
        private bool _updateAvailable;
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

        internal string VersionText => string.IsNullOrEmpty(_installedVersion) ? string.Empty : $"{_installedVersion} -> {UpdateVersion}";

        internal string UpdateVersion => _updateVersion;

        internal string PatchNotesHeaderText => string.IsNullOrEmpty(UpdateVersion) ? string.Empty : $"ChromaGLS {UpdateVersion} Patch Notes";

        internal string PatchNotesBodyText => string.IsNullOrEmpty(_patchNotes) ? "No patch notes provided for this release." : _patchNotes;

        internal bool IsUpdateAvailable => _updateAvailable;

        internal bool IsCurrentUpdateIgnored =>
            _updateAvailable
            && !string.IsNullOrEmpty(UpdateVersion)
            && string.Equals(_getIgnoredVersion?.Invoke(), UpdateVersion, StringComparison.Ordinal);

        internal bool IsDismissedForSession => _updateCheck.IsBannerDismissedForSession;

        public async Task InitializeAsync()
        {
            AvailablePluginUpdate? update = await _updateCheck.CheckOnceAsync();
            if (_disposed)
                return;

            _updateAvailable = update != null;
            _installedVersion = update?.InstalledVersion ?? string.Empty;
            _updateVersion = update?.Version ?? string.Empty;
            _patchNotes = update?.PatchNotes ?? string.Empty;
            Refresh();
        }

        internal void SetMainMenuActive(bool active)
        {
            _mainMenuActive = active;
            Refresh();
        }

        internal void IgnoreCurrentVersion()
        {
            if (_disposed || !_mainMenuActive || !_updateAvailable || string.IsNullOrEmpty(UpdateVersion))
                return;

            _setIgnoredVersion?.Invoke(UpdateVersion);
            _bannerHovered = false;
            Refresh();
        }

        internal void DismissForSession()
        {
            if (_disposed || !_mainMenuActive || !_updateAvailable)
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
            if (_disposed || !_mainMenuActive || !_updateAvailable || IsCurrentUpdateIgnored || IsDismissedForSession)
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
            bool visible = !_disposed && _mainMenuActive && _updateAvailable && !IsCurrentUpdateIgnored && !IsDismissedForSession;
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

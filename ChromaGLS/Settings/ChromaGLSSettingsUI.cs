using System;
using System.Collections.Generic;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Components;
using BeatSaberMarkupLanguage.GameplaySetup;
using ChromaGLS.Updates;
using JetBrains.Annotations;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ChromaGLS.Settings
{
    internal class ChromaGLSSettingsUI : System.IDisposable
    {
        internal const bool FerrofluidTweakMenuEnabled =
#if FERROFLUID_TWEAKS
            true;
#else
            false;
#endif

        private static readonly IList<object> ReflectionQualityOptions = new List<object> { ReflectionQuality.None, ReflectionQuality.Low, ReflectionQuality.High, ReflectionQuality.Ultra };
        private static readonly IList<object> ThinFilmBehaviorOptions = new List<object> { FerrofluidThinFilmBehavior.Low, FerrofluidThinFilmBehavior.Medium, FerrofluidThinFilmBehavior.High };

        private readonly Config _config;
        private readonly ParabolicFloorLight _parabolicFloorLight;
        private readonly ParabolicFloorLightSettingsUI _parabolaUI;
#if FERROFLUID_TWEAKS
        private readonly FerrofluidSettingsUI _ferroUI;
#endif
        private readonly GameplaySetup _gameplaySetup;
        private readonly StartupUpdateCheck _updateCheck;
        private readonly FerrofluidReflectionDownloadUI _packUI;
        private AvailablePluginUpdate? _availableUpdate;
        private bool _disposed;

        [UIComponent("ferrofluid-preview-anchor")]
        private RectTransform _ferrofluidPreviewAnchor = null!;

        [UIObject("plugin-update-button")]
        private GameObject? _pluginUpdateButton;

        [UIComponent("reflection-quality-dropdown")]
        private BeatSaberMarkupLanguage.Components.Settings.DropDownListSetting? _qualityDropdown;

        [UIComponent("thin-film-behavior-dropdown")]
        private BeatSaberMarkupLanguage.Components.Settings.DropDownListSetting? _thinFilmBehaviorDropdown;

        [UIComponent("menu-floor-light-setting")]
        private BeatSaberMarkupLanguage.Components.Settings.ToggleSetting _menuFloorLightSetting = null!;

        [UIComponent("menu-floor-light-tweak")]
        private UnityEngine.UI.Button _menuFloorLightTweak = null!;

        [UIComponent("chroma-menu-settings")]
        private HMUI.ScrollView _menuSettingsScrollView = null!;

        [UIObject("reflection-maps-button")]
        private GameObject? _reflectionMapsButton;

        [UIObject("plugin-update-button")]
        private GameObject? _pluginUpdateButton;

        [UsedImplicitly]
#if !V1_29_1
        private ChromaGLSSettingsUI(
            Config config,
            ParabolicFloorLight parabolicFloorLight,
            GameplaySetup gameplaySetup,
            StartupUpdateCheck updateCheck,
            FerrofluidReflectionDownloadUI packUI)
#else
        private ChromaGLSSettingsUI(
            Config config,
            ParabolicFloorLight parabolicFloorLight,
            StartupUpdateCheck updateCheck,
            FerrofluidReflectionDownloadUI packUI)
#endif
        {
            _config = config;
            _parabolicFloorLight = parabolicFloorLight;
            _packUI = packUI;
            _updateCheck = updateCheck;
            _parabolaUI = new ParabolicFloorLightSettingsUI(config, parabolicFloorLight);
#if FERROFLUID_TWEAKS
            _ferroUI = new FerrofluidSettingsUI(config);
#endif
#if !V1_29_1
            _gameplaySetup = gameplaySetup;
#else
            _gameplaySetup = GameplaySetup.instance;
#endif

            // Build with -p:FerrofluidTweaks=true to show the session-only tuning controls.
#if FERROFLUID_TWEAKS
            _gameplaySetup.AddTab("ChromaGLS", "ChromaGLS.Settings.modifiers.bsml", this);
#else
            _gameplaySetup.AddTab("ChromaGLS", "ChromaGLS.Settings.modifiers-minimal.bsml", this);
#endif
            _ = InitializePluginUpdateButtonAsync();
            _packUI.StatusChanged += RefreshReflectionMapsButton;
            _packUI.QualityChanged += HandleQualityChanged;
            SceneManager.sceneLoaded += HandleSceneLoaded;
            SceneManager.activeSceneChanged += HandleActiveSceneChanged;
            _ = InitializePluginUpdateButtonAsync();
        }

#pragma warning disable CA1822
        internal bool PluginUpdateButtonVisible => _availableUpdate != null;

        internal string PluginUpdateButtonText => _availableUpdate == null ? "Update" : $"Update ({_availableUpdate.Version})";

        [UsedImplicitly]
        [UIValue("enabled")]
        public bool Enabled
        {
            get => _config.Enabled;
            set
            {
                _config.Enabled = value;
                Plugin.SetEnabled(value);
            }
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-border-enabled")]
        public bool FerrofluidBorderEnabled
        {
            get => _config.FerrofluidBorderEnabled;
            set
            {
                _config.FerrofluidBorderEnabled = value;
                Plugin.SetFerrofluidBorderEnabled(value);
            }
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-cube-enabled")]
        public bool FerrofluidCubeEnabled
        {
            get => _config.FerrofluidCubeEnabled;
            set
            {
                SetFidgetToyEnabled(value, enabled => _config.FerrofluidCubeEnabled = enabled, Plugin.SetFerrofluidCubeEnabled);
            }
        }

        [UsedImplicitly]
        [UIValue("ferrofluid-sphere-enabled")]
        public bool FerrofluidSphereEnabled
        {
            get => _config.FerrofluidSphereEnabled;
            set
            {
                SetFidgetToyEnabled(value, enabled => _config.FerrofluidSphereEnabled = enabled, Plugin.SetFerrofluidSphereEnabled);
            }
        }

        [UsedImplicitly]
        [UIValue("fluid-cube-enabled")]
        public bool FluidCubeEnabled
        {
            get => _config.FluidCubeEnabled;
            set
            {
                SetFidgetToyEnabled(value, enabled => _config.FluidCubeEnabled = enabled, Plugin.SetFluidCubeEnabled);
            }
        }

        [UsedImplicitly]
        [UIValue("fluid-sphere-enabled")]
        public bool FluidSphereEnabled
        {
            get => _config.FluidSphereEnabled;
            set
            {
                SetFidgetToyEnabled(value, enabled => _config.FluidSphereEnabled = enabled, Plugin.SetFluidSphereEnabled);
            }
        }

        [UsedImplicitly]
        [UIValue("parabola-light-enabled")]
        public bool ParabolaLightEnabled
        {
            get => _config.ParabolicFloorLightEnabled;
            set => _parabolaUI.SetEnabled(value);
        }

        [UsedImplicitly]
        [UIValue("reflection-quality-options")]
        private IList<object> ReflectionQualityOptionValues => ReflectionQualityOptions;

        [UsedImplicitly]
        [UIValue("reflection-quality")]
        private ReflectionQuality ReflectionQualityValue
        {
            get => _config.ReflectionsQuality;
            set
            {
                if (_packUI != null && _ferrofluidPreviewAnchor != null)
                    _packUI.RequestQuality(value, _ferrofluidPreviewAnchor);
                else
                    _parabolicFloorLight.SetReflectionQuality(value);

                RefreshQuality();
            }
        }

        [UsedImplicitly]
        [UIValue("thin-film-behavior-options")]
        private IList<object> ThinFilmBehaviorOptionValues => ThinFilmBehaviorOptions;

        [UsedImplicitly]
        [UIValue("thin-film-behavior")]
        private FerrofluidThinFilmBehavior ThinFilmBehaviorValue
        {
            get => _config.FerrofluidThinFilmBehavior;
            set
            {
                if (_config.FerrofluidThinFilmBehavior == value)
                    return;

                _config.FerrofluidThinFilmBehavior = value;
                Plugin.ApplyFerrofluidSettings(_config);
                RefreshThinFilmBehavior();
            }
        }

        internal bool PluginUpdateButtonVisible => _availableUpdate != null;

        internal string PluginUpdateButtonText => _availableUpdate == null ? "Update" : $"Update ({_availableUpdate.Version})";

        private bool HasAnyFidgetToyEnabled() =>
            _config.FerrofluidCubeEnabled
            || _config.FerrofluidSphereEnabled
            || _config.FluidCubeEnabled
            || _config.FluidSphereEnabled;

        private void SetFidgetToyEnabled(bool value, Action<bool> applyConfig, Action<bool> applyPlugin)
        {
            bool hadAnyFidgetToy = HasAnyFidgetToyEnabled();
            applyConfig(value);
            applyPlugin(value);
            if (!hadAnyFidgetToy && value)
                _packUI?.NotifyFirstFidgetToyEnabled(_ferrofluidPreviewAnchor);
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode _)
        {
            if (scene.name == "MainMenu")
            {
                _packUI.SetMenuActive(true);
                return;
            }

            if (scene.name != "GameCore")
                return;

            _packUI.SetMenuActive(false);
            _parabolaUI.CloseForGameplay();
#if FERROFLUID_TWEAKS
            _ferroUI.CloseForGameplay();
#endif
        }

        private void HandleActiveSceneChanged(Scene previous, Scene next)
            => HandleSceneLoaded(next, LoadSceneMode.Additive);

#pragma warning restore CA1822

        public void Dispose()
        {
            _disposed = true;
            _packUI.StatusChanged -= RefreshReflectionMapsButton;
            _packUI.QualityChanged -= HandleQualityChanged;
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            SceneManager.activeSceneChanged -= HandleActiveSceneChanged;
#if FERROFLUID_TWEAKS
            _ferroUI.Dispose();
#endif
            _parabolaUI.Dispose();

            // Return the torus to SongCore when BSML destroys the settings tab.
            if (_ferrofluidPreviewAnchor != null)
            {
                ChromaGlsRequirementEffect.RemovePreview(_ferrofluidPreviewAnchor);
            }

            _gameplaySetup.RemoveTab("ChromaGLS");
        }

        [UsedImplicitly]
        [UIAction("#post-parse")]
        private void HandlePostParse()
        {
            RefreshPluginUpdateButton();
            // The scroll mask must reach the selector above the lower tab-content rectangle.
            ConfigureMenuViewport(_menuSettingsScrollView.viewportTransform);
            _menuSettingsScrollView.ScrollTo(0f, false);
            RefreshReflectionMapsButton();
            RefreshPluginUpdateButton();
            RefreshQuality();
            RefreshThinFilmBehavior();

            ParabolicFloorLightAnchorLifecycle parabolaLifecycle = _ferrofluidPreviewAnchor.gameObject.AddComponent<ParabolicFloorLightAnchorLifecycle>();
            parabolaLifecycle.Initialize(_parabolaUI);
            ParabolicFloorLightSettingsUI.PositionTweakButtonLeftOfSwitch(
                (RectTransform)_menuFloorLightTweak.transform,
                (RectTransform)_menuFloorLightSetting.transform.Find("SwitchView"));
#if FERROFLUID_TWEAKS
            FerrofluidSettingsAnchorLifecycle lifecycle = _ferrofluidPreviewAnchor.gameObject.AddComponent<FerrofluidSettingsAnchorLifecycle>();
            lifecycle.Initialize(_ferroUI);
#endif
        }

        private async System.Threading.Tasks.Task InitializePluginUpdateButtonAsync()
        {
            AvailablePluginUpdate? update = await _updateCheck.CheckOnceAsync();
            if (_disposed)
                return;

            _availableUpdate = update;
            RefreshPluginUpdateButton();
        }

        private void RefreshPluginUpdateButton()
        {
            if (_pluginUpdateButton == null)
                return;

            bool available = PluginUpdateButtonVisible;
            _pluginUpdateButton.SetActive(available);
            if (!available)
                return;

            TMPro.TMP_Text? label = _pluginUpdateButton.GetComponentInChildren<TMPro.TMP_Text>(true);
            if (label != null)
                label.text = PluginUpdateButtonText;
        }

        [UsedImplicitly]
        [UIAction("plugin-update-open")]
        private void OpenPluginUpdate()
        {
            if (_availableUpdate != null)
                Application.OpenURL(UpdateBannerPresenter.ReleasesPageUrl);
        }

        private void RefreshReflectionMapsButton()
        {
            if (_reflectionMapsButton != null)
                _reflectionMapsButton.SetActive(_packUI.NeedsDownload);
        }

        private void HandleQualityChanged(ReflectionQuality quality) => RefreshQuality();

        private void RefreshQuality()
        {
            if (_qualityDropdown != null)
                _qualityDropdown.ReceiveValue();
        }

        private void RefreshThinFilmBehavior()
        {
            if (_thinFilmBehaviorDropdown != null)
                _thinFilmBehaviorDropdown.ReceiveValue();
        }

        internal static void ConfigureMenuViewport(RectTransform viewport)
        {
            // Mod tabs are parsed while the GameplaySetup panel is inactive and before
            // TabSelector.Setup links Tab.Selector. Legacy Unity cannot search inactive
            // parents with GetComponentInParent, so walk the known ancestors directly.
            RectTransform scroll = (RectTransform)viewport.parent;
            Transform tabTransform = scroll;
            while (tabTransform.GetComponent<Tab>() == null)
                tabTransform = tabTransform.parent;
            RectTransform selector = (RectTransform)tabTransform.parent.GetComponentInChildren<TabSelector>(true).transform;
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)selector.parent);
            RectTransform parent = (RectTransform)scroll.parent;
            Vector3 selectorBottom = parent.InverseTransformPoint(selector.TransformPoint(new Vector3(0f, selector.rect.yMin, 0f)));
            scroll.offsetMax = new Vector2(scroll.offsetMax.x, selectorBottom.y - parent.rect.yMax);
            viewport.offsetMin = new Vector2(viewport.offsetMin.x, 0f);
            viewport.offsetMax = new Vector2(viewport.offsetMax.x, 0f);
        }

        [UsedImplicitly]
        [UIAction("parabola-open")]
        private void OpenParabolaTweaks() => _parabolaUI.Open(_ferrofluidPreviewAnchor);

        [UsedImplicitly]
        [UIAction("reflection-maps-open")]
        private void OpenReflectionMaps() => _packUI.Open(_ferrofluidPreviewAnchor);

#if FERROFLUID_TWEAKS
        [UsedImplicitly]
        [UIAction("ferro-open")]
        private void OpenFerroTweaks() => _ferroUI.Open(_ferrofluidPreviewAnchor);

        [UsedImplicitly]
        [UIAction("physics-open")]
        private void OpenPhysicsTweaks() => _ferroUI.OpenPhysics(_ferrofluidPreviewAnchor);

        [UsedImplicitly]
        [UIAction("performance-open")]
        private void OpenPerformanceTweaks() => _ferroUI.OpenPerformance(_ferrofluidPreviewAnchor);
#endif

    }
}

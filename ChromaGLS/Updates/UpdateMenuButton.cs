using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Attributes;
using JetBrains.Annotations;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using VRUIControls;
using Zenject;

namespace ChromaGLS.Updates
{
    internal sealed class UpdateMenuButton : IDisposable
    {
        private const string BannerResourceName = "ChromaGLS.Updates.update-banner.bsml";
        private const float BorderThickness = 0.55f;
        private const float ButtonBorderThickness = 0.35f;

        private const string NoGlowMaterialName = "UINoGlow";

        private static readonly Vector2 BannerSize = new(82f, 31f);
        private static readonly Color BackgroundColor = new(0.015f, 0.015f, 0.02f, 1f);
        private static readonly Color BorderColor = new(1f, 0.05f, 0.05f, 1f);
        private static readonly Color PatchNotesBackgroundColor = new(0.015f, 0.02f, 0.03f, 254f / 255f);
        private static readonly Color PatchNotesBorderColor = new(0.45f, 0.8f, 1f, 0.9f);
        private static readonly Color ButtonNormalBackgroundColor = new(0.015f, 0.015f, 0.02f, 1f);
        private static readonly Color InstallButtonBackgroundColor = new Color32(0x11, 0, 0, 0xff);
        private static readonly Color ButtonHoverBackgroundColor = new(0.32f, 0.03f, 0.04f, 1f);
        private static readonly Color ButtonPressedBackgroundColor = new(0.45f, 0.05f, 0.06f, 1f);
        private static readonly Color ButtonNormalBorderColor = new(0.95f, 0.14f, 0.14f, 1f);
        private static readonly Color ButtonHoverBorderColor = new(1f, 0.28f, 0.28f, 1f);
        private static readonly Vector2 CenterAnchor = new(0.5f, 0.5f);

        private readonly MainMenuViewController _mainMenu;
        private readonly DiContainer _container;
        private readonly UpdateBannerPresenter _presenter;
        private readonly PluginUpdateInstaller _installer;
        private GameObject? _host;
        private GameObject? _panel;
        private GameObject? _patchNotesPanel;
        private VRGraphicRaycaster? _raycaster;
        private Sprite? _whiteSprite;
        private UpdateBannerPulse _borderPulse = null!;
        private HMUI.NoTransitionsButton? _installButton;
        private HMUI.NoTransitionsButton _ignoreButton = null!;
        private TMPro.TMP_Text? _installLabel;
        private HMUI.HoverHint? _installHint;
        private Task<bool>? _observedInstallation;
        private bool _disposed;

        [UIObject("update-banner-message")]
        private GameObject? _messageObject;

        [UIObject("update-banner-versions")]
        private GameObject? _versionsObject;

        [UIObject("update-banner-link")]
        private GameObject? _linkObject;

        [UIObject("update-banner-ignore-label")]
        private GameObject? _ignoreLabelObject;

        [UIObject("update-banner-install-label")]
        private GameObject? _installLabelObject;

        [UIObject("update-banner-install-control")]
        private GameObject? _installControlObject;

        [UIObject("update-banner-close-label")]
        private GameObject? _closeLabelObject;

        [UIObject("update-patch-notes-header")]
        private GameObject? _patchNotesHeaderObject;

        [UIObject("update-patch-notes-body")]
        private GameObject? _patchNotesBodyObject;

        [UsedImplicitly]
        private UpdateMenuButton(
            StartupUpdateCheck updateCheck,
            MainMenuViewController mainMenu,
            DiContainer container,
            ChromaGLS.Settings.Config config,
            PluginUpdateInstaller installer)
        {
            _mainMenu = mainMenu;
            _container = container;
            _installer = installer;
            _presenter = new UpdateBannerPresenter(
                updateCheck,
                SetPanelVisible,
                OpenReleasePage,
                SetPatchNotesVisible,
                () => config.IgnoredPluginUpdateVersion,
                version => config.IgnoredPluginUpdateVersion = version);
            _mainMenu.didActivateEvent += HandleMenuActivated;
            if (_mainMenu.isActivated)
                EnsureHost();

            _ = InitializeBannerAsync();
        }

        public void Dispose()
        {
            _disposed = true;
            _mainMenu.didActivateEvent -= HandleMenuActivated;
            if (_host != null)
            {
                UnityEngine.Object.Destroy(_host);
                _host = null;
                _panel = null;
                _patchNotesPanel = null;
                _raycaster = null;
            }

            if (_whiteSprite != null)
            {
                UnityEngine.Object.Destroy(_whiteSprite);
                _whiteSprite = null;
            }

            _presenter.Dispose();
        }

        private async Task InitializeBannerAsync()
        {
            // Keep Unity's synchronization context here. MenuButtons refreshes Unity objects after the background request completes.
            await _presenter.InitializeAsync();
        }

        private void HandleMenuActivated(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
        {
            EnsureHost();
        }

        private void EnsureHost()
        {
            if (_host != null || _disposed)
                return;

            HMUI.Screen? mainScreen = _mainMenu.screen;
            foreach (HMUI.ScreenSystem candidate in Resources.FindObjectsOfTypeAll<HMUI.ScreenSystem>())
            {
                if (candidate.mainScreen == mainScreen)
                {
                    _host = CreateHost(candidate);
                    return;
                }
            }

            Plugin.Log?.Warn("[ChromaGLS] No screen system owns the main menu screen; the update banner cannot attach.");
        }

        private GameObject? CreateHost(HMUI.ScreenSystem screenSystem)
        {
            Material? noGlowMaterial = ResolveNoGlowMaterial();
            if (noGlowMaterial == null)
                return null;

            RectTransform leftScreen = (RectTransform)screenSystem.leftScreen.transform;
            GameObject host = new("ChromaGLS Update Banner", typeof(RectTransform));
            host.SetActive(false);
            Canvas canvas = host.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.overrideSorting = true;
            canvas.sortingOrder = 20;

            // The shared hover panel inherits this density when it moves onto the banner canvas.
            // The default density stretches the borders of its sliced sprite.
            canvas.referencePixelsPerUnit = leftScreen.GetComponentInParent<Canvas>().rootCanvas.referencePixelsPerUnit;

            // The stock hover controller finds its panel bounds from the nearest Canvas that is a screen.
#if PRE_V1_40_8
            host.AddComponent<HMUI.Screen>();
#else
            host.AddComponent<HMUI.ScreenBase>();
#endif

            // ImageView writes the curve radius through uv2, so the channel must exist before the text and images build their meshes.
            canvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord2;
            HMUI.CurvedCanvasSettings hostCurve = host.AddComponent<HMUI.CurvedCanvasSettings>();
            hostCurve.raycastTarget = false;
            HMUI.CurvedCanvasSettings? sourceCurve = leftScreen.GetComponentInChildren<HMUI.CurvedCanvasSettings>(true);
            if (sourceCurve == null)
                sourceCurve = screenSystem.GetComponentInChildren<HMUI.CurvedCanvasSettings>(true);

            float curveRadius = sourceCurve == null ? 0f : sourceCurve.radius;
            hostCurve.SetRadius(curveRadius);
            _whiteSprite = Sprite.Create(
                Texture2D.whiteTexture,
                new Rect(0f, 0f, Texture2D.whiteTexture.width, Texture2D.whiteTexture.height),
                new Vector2(0.5f, 0.5f));
            RectTransform hostRect = (RectTransform)host.transform;
            PositionBannerRoot(hostRect, leftScreen, screenSystem.transform, sourceCurve == null ? null : sourceCurve.transform);
            Vector2 bannerCenter = hostRect.rect.center;

            // Native hint placement assumes a centered screen while the curved canvas origin must stay on its cylinder axis.
            Vector3 curveAxisPosition = hostRect.position;
            hostRect.pivot = CenterAnchor;
            hostRect.sizeDelta = BannerSize + (2f * new Vector2(Mathf.Abs(bannerCenter.x), Mathf.Abs(bannerCenter.y)));
            hostRect.position = curveAxisPosition;
            _panel = BuildPanel(host.transform, noGlowMaterial, bannerCenter);
            _patchNotesPanel = BuildPatchNotesPanel(host.transform, noGlowMaterial, leftScreen, bannerCenter);
            LayoutBannerText((RectTransform)_panel.transform, (RectTransform)_patchNotesPanel.transform, noGlowMaterial);

            // InstantiateComponent injects the native raycaster's PhysicsRaycasterWithCache while the host
            // is still inactive, so its OnEnable canvas caching sees a fully wired component.
            _raycaster = _container.InstantiateComponent<VRGraphicRaycaster>(host);
            _raycaster._blockingMask = 0;
            _raycaster.enabled = false;
            UpdateBannerLifecycle lifecycle = host.AddComponent<UpdateBannerLifecycle>();
            lifecycle.Initialize(_presenter, BeatSaberUI.HoverHintController);
            SetLayerRecursively(host.transform, leftScreen.gameObject.layer);
            host.SetActive(true);
            return host;
        }

        internal static void PositionBannerRoot(RectTransform banner, RectTransform leftScreen, Transform screenSystem, Transform? curveSource)
        {
            banner.SetParent(leftScreen, false);
            banner.anchorMin = new Vector2(0.5f, 1f);
            banner.anchorMax = new Vector2(0.5f, 1f);
            banner.pivot = new Vector2(0.5f, 0f);
            banner.anchoredPosition = new Vector2(0f, 3f);
            banner.sizeDelta = BannerSize;
            banner.SetParent(screenSystem, true);
            if (curveSource == null)
                return;

            // The bend shader wraps vertices around the vertical line through the curved canvas origin,
            // so the host must keep the source rotation/scale and sit on that same axis to share its cylinder.
            banner.rotation = curveSource.rotation;
            Vector3 axisUp = curveSource.up;
            Vector3 desiredPosition = banner.position;
            banner.position = curveSource.position + (axisUp * Vector3.Dot(desiredPosition - curveSource.position, axisUp));

            // The pivot carries the authored left-screen x offset so the unwrapped rect center keeps it
            // while the root transform itself stays on the shared cylinder axis.
            float desiredUnwrappedX = curveSource.InverseTransformPoint(desiredPosition).x;
            Vector2 pivot = banner.pivot;
            pivot.x = 0.5f - (desiredUnwrappedX / BannerSize.x);
            banner.pivot = pivot;
            Vector3 parentScale = screenSystem.lossyScale;
            Vector3 sourceScale = curveSource.lossyScale;
            banner.localScale = new Vector3(
                parentScale.x == 0f ? sourceScale.x : sourceScale.x / parentScale.x,
                parentScale.y == 0f ? sourceScale.y : sourceScale.y / parentScale.y,
                parentScale.z == 0f ? sourceScale.z : sourceScale.z / parentScale.z);
        }

        private static Material? ResolveNoGlowMaterial()
        {
            foreach (Material material in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (material.name == NoGlowMaterialName)
                    return material;
            }

            Plugin.Log?.Warn("[ChromaGLS] The UINoGlow material is not loaded; the update banner cannot suppress its bloom output.");
            return null;
        }

        private GameObject BuildPanel(Transform host, Material noGlowMaterial, Vector2 bannerCenter)
        {
            GameObject panel = new("Panel", typeof(RectTransform));
            panel.SetActive(false);
            RectTransform panelRect = (RectTransform)panel.transform;
            panelRect.SetParent(host, false);
            panelRect.anchorMin = CenterAnchor;
            panelRect.anchorMax = CenterAnchor;
            panelRect.anchoredPosition = bannerCenter;
            panelRect.sizeDelta = BannerSize;

            HMUI.ImageView background = panel.AddComponent<HMUI.ImageView>();
            ConfigureBannerImage(background, BackgroundColor, noGlowMaterial);
            background.raycastTarget = true;

            HMUI.ImageView[] borders =
            {
                CreateBorder(panelRect, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, BorderThickness), noGlowMaterial, BorderColor),
                CreateBorder(panelRect, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, BorderThickness), noGlowMaterial, BorderColor),
                CreateBorder(panelRect, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(BorderThickness, 0f), noGlowMaterial, BorderColor),
                CreateBorder(panelRect, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(BorderThickness, 0f), noGlowMaterial, BorderColor),
            };
            _borderPulse = panel.AddComponent<UpdateBannerPulse>();
            _borderPulse.Initialize(borders);
            panel.AddComponent<UpdateBannerHoverTrigger>().Initialize(_presenter.SetBannerHovered);
            return panel;
        }

        private GameObject BuildPatchNotesPanel(Transform host, Material noGlowMaterial, RectTransform leftScreen, Vector2 bannerCenter)
        {
            GameObject panel = new("PatchNotesPanel", typeof(RectTransform));
            panel.SetActive(false);
            RectTransform panelRect = (RectTransform)panel.transform;
            panelRect.SetParent(host, false);
            panelRect.anchorMin = CenterAnchor;
            panelRect.anchorMax = CenterAnchor;
            panelRect.pivot = new Vector2(0.5f, 1f);
            panelRect.anchoredPosition = bannerCenter - new Vector2(0f, (BannerSize.y * 0.5f) + 3f);
            float width = leftScreen.rect.width > 10f ? Mathf.Clamp(leftScreen.rect.width, 84f, 112f) : 96f;
            float height = leftScreen.rect.height > 10f ? Mathf.Clamp(leftScreen.rect.height, 64f, 84f) : 74f;
            panelRect.sizeDelta = new Vector2(width, height);

            HMUI.ImageView background = panel.AddComponent<HMUI.ImageView>();
            ConfigureBannerImage(background, PatchNotesBackgroundColor, noGlowMaterial);
            CreateBorder(panelRect, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, BorderThickness), noGlowMaterial, PatchNotesBorderColor);
            CreateBorder(panelRect, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, BorderThickness), noGlowMaterial, PatchNotesBorderColor);
            CreateBorder(panelRect, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(BorderThickness, 0f), noGlowMaterial, PatchNotesBorderColor);
            CreateBorder(panelRect, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(BorderThickness, 0f), noGlowMaterial, PatchNotesBorderColor);

            GameObject divider = new("PatchNotesDivider", typeof(RectTransform));
            RectTransform dividerRect = (RectTransform)divider.transform;
            dividerRect.SetParent(panelRect, false);
            dividerRect.anchorMin = new Vector2(0f, 1f);
            dividerRect.anchorMax = new Vector2(1f, 1f);
            dividerRect.pivot = CenterAnchor;
            dividerRect.anchoredPosition = new Vector2(0f, -11f);
            dividerRect.sizeDelta = new Vector2(-8f, 0.35f);
            HMUI.ImageView dividerImage = divider.AddComponent<HMUI.ImageView>();
            ConfigureBannerImage(dividerImage, PatchNotesBorderColor, noGlowMaterial);
            return panel;
        }

        private void ConfigureBannerImage(HMUI.ImageView image, Color color, Material material)
        {
            // ImageView only produces the tessellated curved mesh while a sprite is assigned.
            image.sprite = _whiteSprite;
            image.color = color;
            image.raycastTarget = false;
            image.material = material;
        }

        private HMUI.ImageView CreateBorder(RectTransform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 sizeDelta, Material material, Color color)
        {
            GameObject strip = new("Border", typeof(RectTransform));
            RectTransform rect = (RectTransform)strip.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = sizeDelta;
            HMUI.ImageView image = strip.AddComponent<HMUI.ImageView>();
            ConfigureBannerImage(image, color, material);
            return image;
        }

        private HMUI.NoTransitionsButton BuildActionButton(
            GameObject buttonObject,
            RectTransform parent,
            Vector2 position,
            Vector2 size,
            GameObject labelObject,
            Material noGlowMaterial,
            UnityAction onClick,
            Color? normalBackgroundColor = null)
        {
            RectTransform rect = (RectTransform)buttonObject.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = CenterAnchor;
            rect.anchorMax = CenterAnchor;
            rect.pivot = CenterAnchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;

            HMUI.ImageView background = buttonObject.AddComponent<HMUI.ImageView>();
            Color normalColor = normalBackgroundColor ?? ButtonNormalBackgroundColor;
            ConfigureBannerImage(background, normalColor, noGlowMaterial);
            background.raycastTarget = true;
            HMUI.ImageView[] borders =
            {
                CreateBorder(rect, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, ButtonBorderThickness), noGlowMaterial, ButtonNormalBorderColor),
                CreateBorder(rect, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, ButtonBorderThickness), noGlowMaterial, ButtonNormalBorderColor),
                CreateBorder(rect, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(ButtonBorderThickness, 0f), noGlowMaterial, ButtonNormalBorderColor),
                CreateBorder(rect, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(ButtonBorderThickness, 0f), noGlowMaterial, ButtonNormalBorderColor),
            };

            RectTransform labelRect = (RectTransform)labelObject.transform;
            labelRect.SetParent(rect, false);
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = Vector2.zero;
            TMPro.TMP_Text label = labelObject.GetComponent<TMPro.TMP_Text>();
            label.raycastTarget = false;
            label.fontStyle &= ~TMPro.FontStyles.UpperCase;
            label.alignment = TMPro.TextAlignmentOptions.Center;

            HMUI.NoTransitionsButton button = buttonObject.AddComponent<HMUI.NoTransitionsButton>();
            button.targetGraphic = background;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(onClick);
            button.selectionStateDidChangeEvent += state => ApplyActionButtonState(background, borders, state, normalColor);
            return button;
        }

        private static void ApplyActionButtonState(HMUI.ImageView background, HMUI.ImageView[] borders, HMUI.NoTransitionsButton.SelectionState state, Color normalColor)
        {
            bool highlighted = state == HMUI.NoTransitionsButton.SelectionState.Highlighted;
            bool pressed = state == HMUI.NoTransitionsButton.SelectionState.Pressed;
            background.color = pressed ? ButtonPressedBackgroundColor : highlighted ? ButtonHoverBackgroundColor : normalColor;
            Color borderColor = highlighted || pressed ? ButtonHoverBorderColor : ButtonNormalBorderColor;
            foreach (HMUI.ImageView border in borders)
                border.color = borderColor;
        }

        private void LayoutBannerText(RectTransform panel, RectTransform patchNotesPanel, Material noGlowMaterial)
        {
            GameObject markup = new("Markup", typeof(RectTransform));
            ParseBanner(markup);
            if (_messageObject == null
                || _versionsObject == null
                || _linkObject == null
                || _ignoreLabelObject == null
                || _installControlObject == null
                || _installLabelObject == null
                || _closeLabelObject == null
                || _patchNotesHeaderObject == null
                || _patchNotesBodyObject == null)
            {
                Plugin.Log?.Warn("[ChromaGLS] The update banner markup did not produce its expected elements.");
                UnityEngine.Object.Destroy(markup);
                return;
            }

            PlaceText((RectTransform)_messageObject.transform, panel, new Vector2(0f, 10.5f), new Vector2(64f, 6f));
            BuildActionButton(new GameObject("CloseButton", typeof(RectTransform)), panel, new Vector2(36.25f, 10.5f), new Vector2(6.5f, 6.5f), _closeLabelObject, noGlowMaterial, DismissUpdateClicked);
            PlaceText((RectTransform)_versionsObject.transform, panel, new Vector2(0f, 4.5f), new Vector2(74f, 6f));
            PlaceText((RectTransform)_linkObject.transform, panel, new Vector2(0f, -9.5f), new Vector2(52f, 6f));
            _installControlObject.name = "InstallButton";
            _installButton = BuildActionButton(_installControlObject, panel, new Vector2(-19.5f, -1.75f), new Vector2(36f, 6.5f), _installLabelObject, noGlowMaterial, InstallUpdateClicked, InstallButtonBackgroundColor);
            _installLabel = _installLabelObject.GetComponent<TMPro.TMP_Text>();
            _installHint = _installControlObject.GetComponent<HMUI.HoverHint>();
            _ignoreButton = BuildActionButton(new GameObject("IgnoreButton", typeof(RectTransform)), panel, new Vector2(19.5f, -1.75f), new Vector2(34f, 6.5f), _ignoreLabelObject, noGlowMaterial, IgnoreUpdateClicked);
            _messageObject.GetComponent<Graphic>().raycastTarget = false;
            _versionsObject.GetComponent<Graphic>().raycastTarget = false;
            _linkObject.GetComponent<Graphic>().raycastTarget = true;

            PlacePatchNotesText((RectTransform)_patchNotesHeaderObject.transform, patchNotesPanel, true);
            PlacePatchNotesText((RectTransform)_patchNotesBodyObject.transform, patchNotesPanel, false);
            ConfigurePatchNotesBody(_patchNotesBodyObject.GetComponent<TMPro.TMP_Text>());
            SeedVersionText();
            UnityEngine.Object.Destroy(markup);
        }

        private static void ConfigurePatchNotesBody(TMPro.TMP_Text text)
        {
            text.richText = false;
#if PRE_V1_42_1
            text.enableWordWrapping = true;
#else
            text.textWrappingMode = TMPro.TextWrappingModes.Normal;
#endif
            text.overflowMode = TMPro.TextOverflowModes.Ellipsis;
            text.alignment = TMPro.TextAlignmentOptions.TopLeft;
            text.raycastTarget = false;
        }

        private static void PlacePatchNotesText(RectTransform text, RectTransform panel, bool header)
        {
            text.SetParent(panel, false);
            if (header)
            {
                text.anchorMin = new Vector2(0f, 1f);
                text.anchorMax = new Vector2(1f, 1f);
                text.offsetMin = new Vector2(4f, -10f);
                text.offsetMax = new Vector2(-4f, -3f);
            }
            else
            {
                text.anchorMin = Vector2.zero;
                text.anchorMax = Vector2.one;
                text.offsetMin = new Vector2(4f, 3f);
                text.offsetMax = new Vector2(-4f, -13f);
            }

            Graphic? graphic = text.GetComponent<Graphic>();
            if (graphic != null)
                graphic.raycastTarget = false;
        }

        private static void PlaceText(RectTransform text, RectTransform panel, Vector2 position, Vector2 size)
        {
            text.SetParent(panel, false);
            text.anchorMin = CenterAnchor;
            text.anchorMax = CenterAnchor;
            text.pivot = CenterAnchor;
            text.anchoredPosition = position;
            text.sizeDelta = size;
        }

        private void ParseBanner(GameObject markupRoot)
        {
            using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(BannerResourceName);
            if (stream == null)
                return;

            using StreamReader reader = new(stream);
#if PRE_V1_40_8
            BSMLParser.instance.Parse(reader.ReadToEnd(), markupRoot, this);
#else
            BSMLParser.Instance.Parse(reader.ReadToEnd(), markupRoot, this);
#endif
        }

        private void SetPanelVisible(bool visible)
        {
            if (_panel == null)
                return;

            if (visible)
            {
                SeedVersionText();
                if (_installHint != null)
                    _installHint.text = _presenter.InstallTooltip;

                RefreshInstallButton();
            }

            if (_raycaster != null)
                _raycaster.enabled = visible;
            _panel.SetActive(visible);
        }

        private void SetPatchNotesVisible(bool visible)
        {
            if (_patchNotesPanel == null)
                return;

            if (visible)
                SeedPatchNotesText();

            _patchNotesPanel.SetActive(visible);
        }

        private void SeedVersionText()
        {
            if (_versionsObject != null)
                _versionsObject.GetComponent<TMPro.TMP_Text>().text = _presenter.VersionText;
        }

        private void SeedPatchNotesText()
        {
            if (_patchNotesHeaderObject != null)
                _patchNotesHeaderObject.GetComponent<TMPro.TMP_Text>().text = _presenter.PatchNotesHeaderText;
            if (_patchNotesBodyObject != null)
                _patchNotesBodyObject.GetComponent<TMPro.TMP_Text>().text = _presenter.PatchNotesBodyText;
        }

        private static void SetLayerRecursively(Transform root, int layer)
        {
            root.gameObject.layer = layer;
            foreach (Transform child in root)
                SetLayerRecursively(child, layer);
        }

        [UIAction("open-releases")]
        [UsedImplicitly]
        private void OpenReleasesClicked()
        {
            _presenter.OpenReleases();
        }

        private void IgnoreUpdateClicked()
        {
            _presenter.IgnoreCurrentVersion();
        }

        private void InstallUpdateClicked()
        {
            if (_presenter.Update is AvailablePluginUpdate update)
            {
                _installer.Install(update);
                RefreshInstallButton();
            }
        }

        private void RefreshInstallButton()
        {
            if (_installButton == null || _installLabel == null)
                return;

            Task<bool>? installation = _installer.Installation;
            bool available = _presenter.Update?.DownloadUri != null;
            if (installation == null)
            {
                _installButton.interactable = available;
                _installLabel.text = available ? "Update Now" : "No matching download";
            }
            else if (!installation.IsCompleted)
            {
                _installButton.interactable = false;
                int received = _installer.DownloadedBytes;
                int total = _installer.DownloadSize;
                if (received == 0)
                    _installLabel.text = "Connecting...";
                else if (total == 0)
                    _installLabel.text = $"Downloading {received / 1024f:F0} KB";
                else
                    _installLabel.text = received >= total ? "Preparing update..." : $"Downloading {100L * received / total}%";

                if (_observedInstallation != installation)
                {
                    _observedInstallation = installation;
                    _ = ObserveInstallationAsync(installation);
                }
            }
            else if (installation.Result)
            {
                _messageObject!.GetComponent<TMPro.TMP_Text>().text = "Update staged. Restart Beat Saber.";
                _installButton.gameObject.SetActive(false);
                _ignoreButton.gameObject.SetActive(false);
                _linkObject!.SetActive(false);
                _borderPulse.ShowStagedBorder();
            }
            else
            {
                _installButton.interactable = true;
                _installLabel.text = "Install failed. Retry";
            }
        }

        private async Task ObserveInstallationAsync(Task<bool> installation)
        {
            while (!_disposed && !installation.IsCompleted)
            {
                await Task.WhenAny(installation, Task.Delay(100));
                if (!_disposed && !installation.IsCompleted)
                    RefreshInstallButton();
            }

            if (!_disposed)
                RefreshInstallButton();
        }

        private void DismissUpdateClicked()
        {
            _presenter.DismissForSession();
        }

        private void OpenReleasePage(string url)
        {
            Application.OpenURL(url);
        }
    }
}

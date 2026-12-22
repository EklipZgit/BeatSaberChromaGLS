using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace ChromaGLS.Tests;

[TestFixture]
internal sealed class UpdateCheckTests
{
    [Test]
    public void DebugOverrideMatchesThePluginBuildConfiguration()
    {
        Assembly assembly = Assembly.Load("ChromaGLS");
        bool debug = assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()!.Configuration.StartsWith("Debug-", StringComparison.Ordinal);
        Assert.That(ProductionType("StartupUpdateCheck").GetField("IsDebugBuild")!.GetRawConstantValue(), Is.EqualTo(debug));
    }

    [TestCase("1.0.2", "1.37.1", false, true)]
    [TestCase("1.0.3", "1.37.1", false, false)]
    [TestCase("1.0.45", "1.37.1", false, false)]
    [TestCase("1.0.3+1.37.1", "1.37.1", false, false)]
    [TestCase("1.0.3-beta.1", "1.37.1", false, true)]
    [TestCase("1.0.45", "1.37.1", true, true)]
    [TestCase("1.0.2", "1.29.1", false, false)]
    [TestCase("1.0.45", "1.29.1", true, false)]
    [TestCase("1.0.2", "1.34.2", false, true)]
    [TestCase("1.0.2", "1.44.1_abc", false, true)]
    public void ComparesPluginVersionAndOldestPublishedGameVersion(
        string installedVersion,
        string gameVersion,
        bool debugBuild,
        bool expected)
    {
        Assert.That(Evaluate(Release(), installedVersion, gameVersion, debugBuild) != null, Is.EqualTo(expected));
    }

    [TestCase("v1.0.3")]
    [TestCase("v2026-08-31-1.0.3")]
    public void ReturnsVersionAndBrowserReleasePage(string tag)
    {
        JObject release = Release();
        release["tag_name"] = tag;
        object? update = Evaluate(release, "1.0.2", "1.37.1", false);
        Assert.That(update, Is.Not.Null);
        Assert.That(Property(update!, "Version"), Is.EqualTo("1.0.3"));
        Assert.That(Property(update!, "ReleaseUrl"), Is.EqualTo(release["html_url"]!.Value<string>()));
    }

    [Test]
    public void InstallUsesTheExactGameArchiveFromTheProjectsRelease()
    {
        JObject release = Release();
        JObject asset = (JObject)release["assets"]![2]!;
        asset["digest"] = "sha256:" + new string('a', 64);
        object update = Evaluate(release, "1.0.2", "1.37.1_build", false)!;
        Assert.That(
            ((Uri)Property(update, "DownloadUri")!).AbsoluteUri,
            Is.EqualTo("https://github.com/EklipZgit/BeatSaberChromaGLS/releases/download/v2026-08-31-1.0.3/ChromaGLS-1.0.3%2B1.37.1-bs1.37.1-dcc0ec1.zip"));
        Assert.That(Property(update, "DownloadDigest"), Is.EqualTo(asset["digest"]!.Value<string>()));
    }

    [TestCase("1.44.1", false, "1.42.1")]
    [TestCase("1.44.1", true, "1.44.1")]
    [TestCase("1.42.1.xxxx", true, "1.42.1")]
    [TestCase("1.42.1.1234", true, "1.42.1")]
    [TestCase("1.42.0", true, "1.40.8")]
    public void InstallSelectsTheHighestPublishedTargetAtOrBelowTheRunningGame(string gameVersion, bool publish1441, string expectedTarget)
    {
        JObject release = Release();
        JArray assets = (JArray)release["assets"]!;
        assets.Add(new JObject { ["name"] = "ChromaGLS-1.0.3+1.40.8-bs1.40.8-dcc0ec1.zip" });
        if (publish1441)
            assets.Add(new JObject { ["name"] = "ChromaGLS-1.0.3+1.44.1-bs1.44.1-dcc0ec1.zip" });

        object update = Evaluate(release, "1.0.2", gameVersion, false)!;
        Assert.That(((Uri)Property(update, "DownloadUri")!).AbsolutePath, Does.EndWith($"-bs{expectedTarget}-dcc0ec1.zip"));
    }

    [TestCase("1.0.45", "1.37.1", true)]
    public void KeepsManualUpdateAvailableWithoutAnInstallableRelease(string installedVersion, string gameVersion, bool debugBuild)
    {
        object? update = Evaluate(Release(), installedVersion, gameVersion, debugBuild);
        Assert.That(update, Is.Not.Null);
        Assert.That(Property(update!, "DownloadUri"), Is.Null);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task DownloadReportsPartialBytesBeforeTheArchiveIsReady(bool knownSize)
    {
        object installer = CreateUpdateInstaller();
        byte[] payload = { 1, 2, 3, 4, 5 };
        List<int> progress = new();
        using Stream source = new ChunkedDownload(payload, () =>
        {
            progress.Add((int)InstallerProperty(installer, "DownloadedBytes")!);
            Assert.That(InstallerProperty(installer, "DownloadSize"), Is.EqualTo(knownSize ? payload.Length : 0));
        });
        using MemoryStream archive = new();

        await ReadUpdateDownload(installer, source, archive, knownSize ? payload.Length : null);

        Assert.That(progress, Is.EqualTo(new[] { 0, 2, 4, 5 }));
        Assert.That(InstallerProperty(installer, "DownloadSize"), Is.EqualTo(payload.Length));
        Assert.That(archive.ToArray(), Is.EqualTo(payload));
        Assert.That(archive.Position, Is.Zero);
    }

    [Test]
    public void TruncatedDownloadDoesNotReachTheArchiveStage()
    {
        object installer = CreateUpdateInstaller();
        using MemoryStream source = new(new byte[] { 1, 2 });
        using MemoryStream archive = new();
        Assert.ThrowsAsync<InvalidDataException>(async () => await ReadUpdateDownload(installer, source, archive, 3));
        Assert.That(InstallerProperty(installer, "DownloadedBytes"), Is.EqualTo(2));
        Assert.That(InstallerProperty(installer, "DownloadSize"), Is.EqualTo(3));
    }

    [Test]
    public void StagesOnlyChromaGlsAndReplacesItsPendingCopy()
    {
        byte[] plugin = File.ReadAllBytes(Assembly.Load("ChromaGLS").Location);
        string game = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        string live = Path.Combine(game, "Plugins");
        string pending = Path.Combine(game, "IPA", "Pending", "Plugins");
        byte[] previous = { 1, 2, 3 };
        Directory.CreateDirectory(live);
        Directory.CreateDirectory(pending);
        try
        {
            File.WriteAllBytes(Path.Combine(live, "ChromaGLS.dll"), previous);
            File.WriteAllBytes(Path.Combine(pending, "ChromaGLS.dll"), previous);
            using MemoryStream archive = MakeUpdateArchive(plugin);
            using SHA256 sha256 = SHA256.Create();
            string digest = "sha256:" + BitConverter.ToString(sha256.ComputeHash(archive.ToArray())).Replace("-", string.Empty);
            StageUpdateArchive(archive, game, digest);
            Assert.That(File.ReadAllBytes(Path.Combine(pending, "ChromaGLS.dll")).SequenceEqual(plugin), Is.True);
            Assert.That(File.ReadAllBytes(Path.Combine(live, "ChromaGLS.dll")), Is.EqualTo(previous));
            Assert.That(Directory.GetFiles(pending), Has.Length.EqualTo(1));
            Assert.That(Directory.GetFiles(Path.Combine(game, "IPA")), Is.Empty);
        }
        finally
        {
            Directory.Delete(game, recursive: true);
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public void FailedValidationKeepsThePreviousStagedUpdate(bool wrongDigest)
    {
        byte[] otherAssembly = File.ReadAllBytes(typeof(UpdateCheckTests).Assembly.Location);
        string game = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        string pending = Path.Combine(game, "IPA", "Pending", "Plugins");
        string staged = Path.Combine(pending, "ChromaGLS.dll");
        byte[] previous = { 1, 2, 3 };
        Directory.CreateDirectory(pending);
        try
        {
            File.WriteAllBytes(staged, previous);
            using MemoryStream archive = MakeUpdateArchive(otherAssembly);
            string? digest = wrongDigest ? "sha256:" + new string('0', 64) : null;
            TargetInvocationException? failure = Assert.Throws<TargetInvocationException>(() => StageUpdateArchive(archive, game, digest));
            Assert.That(failure!.InnerException, Is.TypeOf<InvalidDataException>());
            Assert.That(File.ReadAllBytes(staged), Is.EqualTo(previous));
            Assert.That(Directory.GetFiles(Path.Combine(game, "IPA")), Is.Empty);
        }
        finally
        {
            Directory.Delete(game, recursive: true);
        }
    }

    [TestCase("1.0.2", "1.0.2")]
    [TestCase("1.0.2-beta.1", "1.0.2-beta.1")]
    [TestCase("1.0.2+1.37.1", "1.0.2")]
    [TestCase("1.0.2_abc", "1.0.2")]
    public void ReturnsInstalledVersionWithoutBuildMetadata(string installedVersion, string expectedInstalled)
    {
        object? update = Evaluate(Release(), installedVersion, "1.37.1", true);
        Assert.That(update, Is.Not.Null);
        Assert.That(Property(update!, "InstalledVersion"), Is.EqualTo(expectedInstalled));
        Assert.That(Property(update!, "Version"), Is.EqualTo("1.0.3"));
    }

    [Test]
    public void ExtractsAndNormalizesReleasePatchNotes()
    {
        JObject release = Release();
        release["body"] = "  First line\r\nSecond line\rThird line\n\n  ";
        object? update = Evaluate(release, "1.0.2", "1.37.1", false);
        Assert.That(update, Is.Not.Null);
        Assert.That(Property(update!, "PatchNotes"), Is.EqualTo("First line\nSecond line\nThird line"));
    }

    [Test]
    public void MissingOrNullReleasePatchNotesEvaluateToEmptyText()
    {
        object? missing = Evaluate(Release(), "1.0.2", "1.37.1", false);
        Assert.That(missing, Is.Not.Null);
        Assert.That(Property(missing!, "PatchNotes"), Is.EqualTo(string.Empty));

        JObject release = Release();
        release["body"] = null;
        object? nullBody = Evaluate(release, "1.0.2", "1.37.1", false);
        Assert.That(nullBody, Is.Not.Null);
        Assert.That(Property(nullBody!, "PatchNotes"), Is.EqualTo(string.Empty));
    }

    [Test]
    public async Task UpdateBannerExposesVersionAndPatchNoteText()
    {
        JObject release = Release();
        release["body"] = "Hover notes\nwith details";
        object presenter = CreatePresenter(CreateChecker(() => Task.FromResult(release.ToString())), _ => { }, _ => { });
        await InitializeBanner(presenter);

        Assert.That(BannerProperty(presenter, "VersionText"), Is.EqualTo("1.0.2 -> 1.0.3"));
        Assert.That(BannerProperty(presenter, "UpdateVersion"), Is.EqualTo("1.0.3"));
        Assert.That(BannerProperty(presenter, "PatchNotesHeaderText"), Is.EqualTo("ChromaGLS 1.0.3 Patch Notes"));
        Assert.That(BannerProperty(presenter, "PatchNotesBodyText"), Is.EqualTo("Hover notes\nwith details"));
        Assert.That(
            BannerProperty(presenter, "InstallTooltip"),
            Is.EqualTo("Installs ChromaGLS-1.0.3+1.37.1-bs1.37.1-dcc0ec1.zip to IPA/Pending/Plugins after downloading from GitHub. Requires restarting the game for the new version to take effect."));
        Assert.That(BannerProperty(presenter, "IsUpdateAvailable"), Is.EqualTo(true));
        Assert.That(BannerProperty(presenter, "IsCurrentUpdateIgnored"), Is.EqualTo(false));
    }

    [Test]
    public async Task UpdateBannerPatchNotesUseFallbackForEmptyReleaseBody()
    {
        object presenter = CreatePresenter(CreateChecker(() => Task.FromResult(Release().ToString())), _ => { }, _ => { });
        await InitializeBanner(presenter);
        Assert.That(BannerProperty(presenter, "PatchNotesBodyText"), Is.EqualTo("No patch notes provided for this release."));
    }

    [Test]
    public async Task IgnoreCurrentVersionPersistsHidesAndOnlySuppressesThatVersion()
    {
        object config = NewConfig();
        string IgnoredVersion() => (string)config.GetType().GetProperty("IgnoredPluginUpdateVersion")!.GetValue(config)!;
        void SetIgnoredVersion(string version) => config.GetType().GetProperty("IgnoredPluginUpdateVersion")!.SetValue(config, version);
        List<bool> shown = new();
        List<bool> patchNotesShown = new();
        List<string> opened = new();
        object presenter = CreatePresenter(
            CreateChecker(() => Task.FromResult(Release().ToString())),
            shown.Add,
            opened.Add,
            patchNotesShown.Add,
            IgnoredVersion,
            SetIgnoredVersion);
        SetBannerMenuActive(presenter, true);
        await InitializeBanner(presenter);
        SetBannerHovered(presenter, true);
        Assert.That(shown, Is.EqualTo(new[] { true }));
        Assert.That(patchNotesShown, Is.EqualTo(new[] { true }));

        IgnoreBannerUpdate(presenter);

        Assert.That(IgnoredVersion(), Is.EqualTo("1.0.3"), "Ignoring must persist the exact target version.");
        Assert.That(BannerProperty(presenter, "IsCurrentUpdateIgnored"), Is.EqualTo(true));
        Assert.That(patchNotesShown, Is.EqualTo(new[] { true, false }), "Ignoring must close the hover window immediately.");
        Assert.That(shown, Is.EqualTo(new[] { true, false }), "Ignoring must hide the banner immediately.");
        OpenBannerReleases(presenter);
        Assert.That(opened, Is.Empty, "The release link remains blocked after the version is ignored.");

        List<bool> sameVersionShown = new();
        object sameVersionPresenter = CreatePresenter(
            CreateChecker(() => Task.FromResult(Release().ToString())),
            sameVersionShown.Add,
            _ => { },
            null,
            IgnoredVersion,
            SetIgnoredVersion);
        SetBannerMenuActive(sameVersionPresenter, true);
        await InitializeBanner(sameVersionPresenter);
        Assert.That(sameVersionShown, Is.Empty, "A later menu session must not resurrect the ignored version.");

        JObject newerRelease = Release();
        newerRelease["tag_name"] = "v1.0.4";
        newerRelease["html_url"] = "https://github.com/EklipZgit/BeatSaberChromaGLS/releases/tag/v1.0.4";
        List<bool> newerVersionShown = new();
        object newerVersionPresenter = CreatePresenter(
            CreateChecker(() => Task.FromResult(newerRelease.ToString())),
            newerVersionShown.Add,
            _ => { },
            null,
            IgnoredVersion,
            SetIgnoredVersion);
        SetBannerMenuActive(newerVersionPresenter, true);
        await InitializeBanner(newerVersionPresenter);
        Assert.That(newerVersionShown, Is.EqualTo(new[] { true }), "A newer version must ignore the older persisted ignore entry.");
    }

    [Test]
    public async Task PatchNotesHoverTogglesCleanlyWithoutDuplicateCallbacks()
    {
        List<bool> patchNotesShown = new();
        object presenter = CreatePresenter(
            CreateChecker(() => Task.FromResult(Release().ToString())),
            _ => { },
            _ => { },
            patchNotesShown.Add);
        SetBannerMenuActive(presenter, true);
        await InitializeBanner(presenter);

        SetBannerHovered(presenter, true);
        SetBannerHovered(presenter, true);
        Assert.That(patchNotesShown, Is.EqualTo(new[] { true }), "Repeated banner hover must not duplicate the hover window.");

        SetBannerHovered(presenter, false);
        Assert.That(patchNotesShown, Is.EqualTo(new[] { true, false }), "Leaving the banner must hide the hover window immediately.");
    }

    [Test]
    public async Task PatchNotesHoverIgnoresHiddenBannerAndStopsOnDeactivateAndDispose()
    {
        List<string> events = new();
        object presenter = CreatePresenter(
            CreateChecker(() => Task.FromResult(Release().ToString())),
            visible => events.Add("banner:" + visible),
            _ => { },
            visible => events.Add("patch:" + visible));
        await InitializeBanner(presenter);
        SetBannerHovered(presenter, true);
        Assert.That(events, Is.Empty, "Hovering while the banner is hidden must do nothing.");

        SetBannerMenuActive(presenter, true);
        SetBannerHovered(presenter, true);
        Assert.That(events, Is.EqualTo(new[] { "banner:True", "patch:True" }));
        SetBannerMenuActive(presenter, false);
        Assert.That(events, Is.EqualTo(new[] { "banner:True", "patch:True", "patch:False", "banner:False" }), "Deactivation must close the hover window before or with the banner.");

        SetBannerMenuActive(presenter, true);
        SetBannerHovered(presenter, true);
        DisposeBanner(presenter);
        Assert.That(events, Is.EqualTo(new[]
        {
            "banner:True",
            "patch:True",
            "patch:False",
            "banner:False",
            "banner:True",
            "patch:True",
            "patch:False",
            "banner:False",
        }), "Disposal must close the hover window before or with the banner.");
    }

    [Test]
    public async Task DismissForSessionPersistsAcrossMenuRecreationButNotRestart()
    {
        List<string> persistedIgnoredVersions = new();
        List<bool> patchNotesShown = new();
        List<bool> shown = new();
        List<string> opened = new();
        object checker = CreateChecker(() => Task.FromResult(Release().ToString()));
        object presenter = CreatePresenter(
            checker,
            shown.Add,
            opened.Add,
            patchNotesShown.Add,
            () => string.Empty,
            persistedIgnoredVersions.Add);
        SetBannerMenuActive(presenter, true);
        await InitializeBanner(presenter);
        SetBannerHovered(presenter, true);
        Assert.That(shown, Is.EqualTo(new[] { true }));
        Assert.That(patchNotesShown, Is.EqualTo(new[] { true }));

        DismissBannerForSession(presenter);

        Assert.That(shown, Is.EqualTo(new[] { true, false }), "Dismissing must hide the banner immediately.");
        Assert.That(patchNotesShown, Is.EqualTo(new[] { true, false }), "Dismissing must close the hover window immediately.");
        Assert.That(persistedIgnoredVersions, Is.Empty, "Session dismissal must not write the persisted ignored-version setting.");
        Assert.That(BannerProperty(presenter, "IsDismissedForSession"), Is.EqualTo(true));
        OpenBannerReleases(presenter);
        Assert.That(opened, Is.Empty, "The release link remains blocked after session dismissal.");

        List<bool> recreatedShown = new();
        object recreatedPresenter = CreatePresenter(
            checker,
            recreatedShown.Add,
            opened.Add,
            null,
            () => string.Empty,
            persistedIgnoredVersions.Add);
        SetBannerMenuActive(recreatedPresenter, true);
        await InitializeBanner(recreatedPresenter);
        Assert.That(recreatedShown, Is.Empty, "A new menu presenter using the same app-scoped checker simulates returning from a map and must stay dismissed.");
        Assert.That(BannerProperty(recreatedPresenter, "IsDismissedForSession"), Is.EqualTo(true));

        List<bool> restartedShown = new();
        object restartedPresenter = CreatePresenter(
            CreateChecker(() => Task.FromResult(Release().ToString())),
            restartedShown.Add,
            opened.Add,
            null,
            () => string.Empty,
            persistedIgnoredVersions.Add);
        SetBannerMenuActive(restartedPresenter, true);
        await InitializeBanner(restartedPresenter);
        Assert.That(restartedShown, Is.EqualTo(new[] { true }), "A fresh app-scoped checker simulates restarting Beat Saber and must show the banner again.");
        Assert.That(BannerProperty(restartedPresenter, "IsDismissedForSession"), Is.EqualTo(false));
    }

    [Test]
    public void UpdateBannerHoverTriggerReportsEnterExitAndDisable()
    {
        object trigger = FormatterServices.GetUninitializedObject(ProductionType("UpdateBannerHoverTrigger"));
        List<bool> hovered = new();
        trigger.GetType().GetMethod("Initialize", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(trigger, new object[] { (Action<bool>)hovered.Add });
        MethodInfo enter = trigger.GetType().GetMethod("OnPointerEnter")!;
        MethodInfo exit = trigger.GetType().GetMethod("OnPointerExit")!;
        MethodInfo disable = trigger.GetType().GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic)!;

        enter.Invoke(trigger, new object?[] { null });
        exit.Invoke(trigger, new object?[] { null });
        enter.Invoke(trigger, new object?[] { null });
        disable.Invoke(trigger, null);

        Assert.That(hovered, Is.EqualTo(new[] { true, false, true, false }));
    }

    [Test]
    public async Task SettingsUpdateButtonShowsForOutOfDateInstallEvenWhenBannerVersionIsIgnored()
    {
        object checker = CreateChecker(() => Task.FromResult(Release().ToString()));
        List<bool> bannerShown = new();
        object presenter = CreatePresenter(
            checker,
            bannerShown.Add,
            _ => { },
            null,
            () => "1.0.3",
            _ => { });
        SetBannerMenuActive(presenter, true);
        await InitializeBanner(presenter);
        Assert.That(bannerShown, Is.Empty, "The ignored banner version must stay suppressed while the settings button remains available.");

        object settings = CreateUninitializedSettingsUi(checker);
        await InitializeSettingsUpdateButton(settings);
        Assert.That(SettingsProperty(settings, "PluginUpdateButtonVisible"), Is.EqualTo(true));
        Assert.That(SettingsProperty(settings, "PluginUpdateButtonText"), Is.EqualTo("Update (1.0.3)"));
    }

    [Test]
    public async Task SettingsUpdateButtonShowsWhenBannerIsDismissedForSession()
    {
        object checker = CreateChecker(() => Task.FromResult(Release().ToString()));
        List<bool> bannerShown = new();
        object presenter = CreatePresenter(checker, bannerShown.Add, _ => { });
        SetBannerMenuActive(presenter, true);
        await InitializeBanner(presenter);
        DismissBannerForSession(presenter);
        Assert.That(bannerShown, Is.EqualTo(new[] { true, false }), "The session dismissal must suppress only the banner.");

        object settings = CreateUninitializedSettingsUi(checker);
        await InitializeSettingsUpdateButton(settings);
        Assert.That(SettingsProperty(settings, "PluginUpdateButtonVisible"), Is.EqualTo(true));
        Assert.That(SettingsProperty(settings, "PluginUpdateButtonText"), Is.EqualTo("Update (1.0.3)"));
    }

    [Test]
    public async Task SettingsUpdateButtonStaysHiddenWhenUpToDateOrCheckFails()
    {
        object settings = CreateUninitializedSettingsUi(CreateChecker(() => Task.FromResult("invalid JSON")));
        await InitializeSettingsUpdateButton(settings);
        Assert.That(SettingsProperty(settings, "PluginUpdateButtonVisible"), Is.EqualTo(false));
        Assert.That(SettingsProperty(settings, "PluginUpdateButtonText"), Is.EqualTo("Update"));
    }

    [Test]
    public void SettingsUpdateButtonMarkupAndActionAreBound()
    {
        foreach (string resource in new[] { "ChromaGLS.Settings.modifiers-minimal.bsml", "ChromaGLS.Settings.modifiers.bsml" })
        {
            using Stream? stream = Assembly.Load("ChromaGLS").GetManifestResourceStream(resource);
            Assert.That(stream, Is.Not.Null, resource + " must stay embedded.");
            using StreamReader reader = new(stream!);
            System.Xml.Linq.XDocument markup = System.Xml.Linq.XDocument.Parse(reader.ReadToEnd());
            System.Xml.Linq.XElement? button = markup.Descendants()
                .FirstOrDefault(e => e.Attribute("id")?.Value == "plugin-update-button");
            Assert.That(button, Is.Not.Null, resource + " needs the plugin update button.");
            Assert.That(button!.Attribute("on-click")?.Value, Is.EqualTo("plugin-update-open"));
        }

        Assert.That(UiActionExists(PluginType("ChromaGLS.Settings.ChromaGLSSettingsUI"), "plugin-update-open"), Is.True, "The settings host must expose the plugin-update-open UI action.");
    }

    [Test]
    public async Task UpdateBannerVersionTextStaysEmptyWhileCheckIsPending()
    {
        TaskCompletionSource<string> response = new();
        object presenter = CreatePresenter(CreateChecker(() => response.Task), _ => { }, _ => { });
        Assert.That(BannerVersionText(presenter), Is.EqualTo(string.Empty));
        Task initialize = InitializeBanner(presenter);
        Assert.That(BannerVersionText(presenter), Is.EqualTo(string.Empty), "The version line must stay empty until the release response resolves.");
        response.SetResult(Release().ToString());
        await initialize;
        Assert.That(BannerVersionText(presenter), Is.EqualTo("1.0.2 -> 1.0.3"), "A resolved release must produce the installed -> latest pair.");
    }

    [Test]
    public async Task UpdateBannerVersionTextIsSetBeforeRevealWhenResponseArrivesFirst()
    {
        string? atReveal = null;
        object? presenter = null;
        presenter = CreatePresenter(
            CreateChecker(() => Task.FromResult(Release().ToString())),
            visible =>
            {
                if (visible)
                {
                    atReveal = BannerVersionText(presenter!);
                }
            },
            _ => { });
        await InitializeBanner(presenter);
        SetBannerMenuActive(presenter, true);
        Assert.That(atReveal, Is.EqualTo("1.0.2 -> 1.0.3"), "The reveal callback must see the populated version pair.");
    }

    [Test]
    public async Task UpdateBannerVersionTextIsSetBeforeRevealInsideActiveMenu()
    {
        string? atReveal = null;
        object? presenter = null;
        TaskCompletionSource<string> response = new();
        presenter = CreatePresenter(
            CreateChecker(() => response.Task),
            visible =>
            {
                if (visible)
                {
                    atReveal = BannerVersionText(presenter!);
                }
            },
            _ => { });
        SetBannerMenuActive(presenter, true);
        Task initialize = InitializeBanner(presenter);
        response.SetResult(Release().ToString());
        await initialize;
        Assert.That(atReveal, Is.EqualTo("1.0.2 -> 1.0.3"), "The reveal callback must see the populated version pair.");
    }

    [Test]
    public async Task UpdateBannerVersionTextStaysEmptyWhenDisposedBeforeResponse()
    {
        TaskCompletionSource<string> response = new();
        object presenter = CreatePresenter(CreateChecker(() => response.Task), _ => { }, _ => { });
        Task initialize = InitializeBanner(presenter);
        DisposeBanner(presenter);
        response.SetResult(Release().ToString());
        await initialize;
        Assert.That(BannerVersionText(presenter), Is.EqualTo(string.Empty), "A disposed banner must never populate the version line.");
    }

    [Test]
    public async Task UpdateBannerVersionTextStaysEmptyWithoutAnUpdate()
    {
        object presenter = CreatePresenter(CreateChecker(() => Task.FromResult("invalid JSON")), _ => { }, _ => { });
        await InitializeBanner(presenter);
        Assert.That(BannerVersionText(presenter), Is.EqualTo(string.Empty), "A failed or empty check must leave the version line empty.");
    }

    [TestCase("draft")]
    [TestCase("prerelease")]
    public void IgnoresUnpublishedAndPreviewReleasesEvenInDebug(string flag)
    {
        JObject release = Release();
        release[flag] = true;
        Assert.That(Evaluate(release, "1.0.2", "1.37.1", true), Is.Null);
    }

    [TestCase("tag_name", "not-a-version")]
    [TestCase("tag_name", "v2026-08-31-1.0.3-beta")]
    [TestCase("html_url", "https://example.com/release")]
    [TestCase("html_url", "http://github.com/EklipZgit/BeatSaberChromaGLS/releases/tag/v1.0.3")]
    public void IgnoresInvalidReleaseMetadata(string key, string value)
    {
        JObject release = Release();
        release[key] = value;
        Assert.That(Evaluate(release, "1.0.2", "1.37.1", true), Is.Null);
    }

    [Test]
    public void RequiresPublishedChromaGlsGameArchives()
    {
        JObject release = Release();
        release["assets"] = new JArray(new JObject { ["name"] = "OtherMod-bs1.29.1.zip" });
        Assert.That(Evaluate(release, "1.0.2", "1.37.1", true), Is.Null);
        release.Remove("assets");
        Assert.That(Evaluate(release, "1.0.2", "1.37.1", true), Is.Null);
    }

    [Test]
    public void ComparesNumericVersionComponents()
    {
        JObject release = Release();
        release["tag_name"] = "v2026-10-15-1.0.10";
        Assert.That(Evaluate(release, "1.0.9", "1.37.1", false), Is.Not.Null);
    }

    [Test]
    public async Task StartupCheckSharesOneRequestAcrossMenuRecreation()
    {
        int requests = 0;
        TaskCompletionSource<string> response = new();
        object checker = CreateChecker(() =>
        {
            requests++;
            return response.Task;
        });
        Task first = Check(checker);
        Task second = Check(checker);
        Assert.That(second, Is.SameAs(first));
        Assert.That(requests, Is.EqualTo(1));
        response.SetResult(Release().ToString());
        await first;
        Assert.That(Property(first, "Result"), Is.Not.Null);
        Assert.That(Check(checker), Is.SameAs(first));
        Assert.That(requests, Is.EqualTo(1));
    }

    [TestCase("network")]
    [TestCase("timeout")]
    [TestCase("json")]
    public async Task FailedChecksStayQuietAndAreNotRetried(string failure)
    {
        int requests = 0;
        object checker = CreateChecker(() =>
        {
            requests++;
            if (failure == "network")
                throw new System.Net.Http.HttpRequestException("Offline");

            if (failure == "timeout")
                throw new TaskCanceledException();

            return Task.FromResult("invalid JSON");
        });
        Task check = Check(checker);
        await check;
        Assert.That(Property(check, "Result"), Is.Null);
        Assert.That(Check(checker), Is.SameAs(check));
        Assert.That(requests, Is.EqualTo(1));
    }

    [Test]
    public async Task UpdateBannerWaitsForMenuActivationBeforeShowing()
    {
        List<bool> shown = new();
        List<string> opened = new();
        TaskCompletionSource<string> response = new();
        object presenter = CreatePresenter(CreateChecker(() => response.Task), shown.Add, opened.Add);
        SetBannerMenuActive(presenter, false);
        Task initialize = InitializeBanner(presenter);
        response.SetResult(Release().ToString());
        await initialize;
        Assert.That(shown, Is.Empty, "An update that arrives before the main menu activates must stay hidden.");
        SetBannerMenuActive(presenter, true);
        Assert.That(shown, Is.EqualTo(new[] { true }), "Activating the main menu with an available update must show the banner.");
        OpenBannerReleases(presenter);
        Assert.That(opened, Is.EqualTo(new[] { "https://github.com/EklipZgit/BeatSaberChromaGLS/releases" }), "The link must open the general releases page, not a tag-specific URL.");
    }

    [Test]
    public async Task UpdateBannerAppearsWhenResponseArrivesInsideActiveMenu()
    {
        List<bool> shown = new();
        TaskCompletionSource<string> response = new();
        object presenter = CreatePresenter(CreateChecker(() => response.Task), shown.Add, _ => { });
        SetBannerMenuActive(presenter, true);
        Task initialize = InitializeBanner(presenter);
        Assert.That(shown, Is.Empty, "Nothing may render while the release request is still pending.");
        response.SetResult(Release().ToString());
        await initialize;
        Assert.That(shown, Is.EqualTo(new[] { true }), "A response arriving while the menu is active must show the banner immediately.");
    }

    [Test]
    public async Task UpdateBannerHidesOnDeactivateAndBlocksClicks()
    {
        List<bool> shown = new();
        List<string> opened = new();
        object presenter = CreatePresenter(CreateChecker(() => Task.FromResult(Release().ToString())), shown.Add, opened.Add);
        SetBannerMenuActive(presenter, true);
        await InitializeBanner(presenter);
        SetBannerMenuActive(presenter, false);
        Assert.That(shown, Is.EqualTo(new[] { true, false }), "Leaving the main menu must hide the banner.");
        OpenBannerReleases(presenter);
        Assert.That(opened, Is.Empty, "A click cannot reach the browser while the banner is hidden.");
    }

    [Test]
    public async Task UpdateBannerReactivatesWithoutRefetchingOrDuplicating()
    {
        int requests = 0;
        List<bool> shown = new();
        object presenter = CreatePresenter(
            CreateChecker(() =>
            {
                requests++;
                return Task.FromResult(Release().ToString());
            }),
            shown.Add,
            _ => { });
        SetBannerMenuActive(presenter, true);
        await InitializeBanner(presenter);
        SetBannerMenuActive(presenter, false);
        SetBannerMenuActive(presenter, true);
        Assert.That(shown, Is.EqualTo(new[] { true, false, true }), "Returning from gameplay must re-show the same banner without restarting the check.");
        Assert.That(requests, Is.EqualTo(1), "Menu reactivation must reuse the cached startup request.");
    }

    [Test]
    public async Task UpdateBannerDisposedBeforeResponseStaysSilent()
    {
        List<bool> shown = new();
        List<string> opened = new();
        TaskCompletionSource<string> response = new();
        object presenter = CreatePresenter(CreateChecker(() => response.Task), shown.Add, opened.Add);
        SetBannerMenuActive(presenter, true);
        Task initialize = InitializeBanner(presenter);
        DisposeBanner(presenter);
        response.SetResult(Release().ToString());
        await initialize;
        SetBannerMenuActive(presenter, true);
        OpenBannerReleases(presenter);
        Assert.That(shown, Is.Empty, "A disposed banner must never become visible from a late response.");
        Assert.That(opened, Is.Empty, "A disposed banner must never open the browser.");
    }

    [Test]
    public async Task UpdateBannerDisposeAfterShowingHidesOnceThenStaysSilent()
    {
        List<bool> shown = new();
        object presenter = CreatePresenter(CreateChecker(() => Task.FromResult(Release().ToString())), shown.Add, _ => { });
        SetBannerMenuActive(presenter, true);
        await InitializeBanner(presenter);
        DisposeBanner(presenter);
        SetBannerMenuActive(presenter, false);
        SetBannerMenuActive(presenter, true);
        Assert.That(shown, Is.EqualTo(new[] { true, false }), "Dispose must hide the banner exactly once and ignore later menu events.");
    }

    [Test]
    public async Task UpdateBannerNeverShowsWithoutAnUpdate()
    {
        List<bool> shown = new();
        List<string> opened = new();
        object presenter = CreatePresenter(CreateChecker(() => Task.FromResult("invalid JSON")), shown.Add, opened.Add);
        SetBannerMenuActive(presenter, true);
        await InitializeBanner(presenter);
        OpenBannerReleases(presenter);
        Assert.That(shown, Is.Empty, "A failed or empty check must leave the menu untouched.");
        Assert.That(opened, Is.Empty);
    }

    [Test]
    public async Task UpdateBannerDoesNotOpenBrowserOnResponseArrival()
    {
        List<string> opened = new();
        object presenter = CreatePresenter(CreateChecker(() => Task.FromResult(Release().ToString())), _ => { }, opened.Add);
        SetBannerMenuActive(presenter, true);
        await InitializeBanner(presenter);
        Assert.That(opened, Is.Empty, "Showing the banner must never launch the browser by itself.");
        OpenBannerReleases(presenter);
        OpenBannerReleases(presenter);
        Assert.That(opened, Has.Count.EqualTo(2), "Each deliberate click opens the browser once.");
    }

    [Test]
    public void UpdateBannerMarkupDeclaresNoticeLinksIgnoreAndPatchNotes()
    {
        using Stream? stream = Assembly.Load("ChromaGLS").GetManifestResourceStream("ChromaGLS.Updates.update-banner.bsml");
        Assert.That(stream, Is.Not.Null, "The update banner layout must ship as an embedded BSML resource.");
        using StreamReader reader = new(stream!);
        System.Xml.Linq.XDocument markup = System.Xml.Linq.XDocument.Parse(reader.ReadToEnd());

        System.Xml.Linq.XElement? message = markup.Descendants()
            .FirstOrDefault(e => e.Attribute("id")?.Value == "update-banner-message");
        Assert.That(message, Is.Not.Null);
        Assert.That(message!.Attribute("text")?.Value, Is.EqualTo("ChromaGLS has an update available!"));

        foreach (string id in new[]
        {
            "update-banner-versions",
            "update-banner-link",
            "update-banner-install-label",
            "update-banner-ignore-label",
            "update-banner-close-label",
            "update-patch-notes-header",
            "update-patch-notes-body",
        })
        {
            Assert.That(markup.Descendants().Any(e => e.Attribute("id")?.Value == id), Is.True, id + " must exist in the update banner markup.");
        }

        Assert.That(markup.Descendants().Any(e => e.Name.LocalName == "button"), Is.False, "The banner must not use low-resolution PracticeButton prefabs.");
        Assert.That(markup.Descendants().Any(e => e.Attribute("id")?.Value == "update-banner-installed-version"), Is.False, "The version pair must be one plain text element.");
        Assert.That(markup.Descendants().Any(e => e.Attribute("id")?.Value == "update-banner-target-version"), Is.False, "The target version must not remain a separate link.");

        System.Xml.Linq.XElement versions = markup.Descendants().Single(e => e.Attribute("id")?.Value == "update-banner-versions");
        Assert.That(versions.Name.LocalName, Is.EqualTo("text"), "The version pair must be plain text rather than clickable text.");
        Assert.That(versions.Attribute("on-click"), Is.Null, "The plain version pair must not be clickable.");

        System.Xml.Linq.XElement link = markup.Descendants().Single(e => e.Attribute("id")?.Value == "update-banner-link");
        Assert.That(link.Name.LocalName, Is.EqualTo("clickable-text"));
        Assert.That(link.Attribute("text")?.Value, Is.EqualTo("<u>Open GitHub Release Page</u>"));
        Assert.That(link.Attribute("hover-hint")?.Value, Is.EqualTo("Open the release page in your browser"));
        Assert.That(link.Attribute("on-click")?.Value, Is.EqualTo("open-releases"), "The release link must open the releases page.");

        System.Xml.Linq.XElement installLabel = markup.Descendants().Single(e => e.Attribute("id")?.Value == "update-banner-install-label");
        Assert.That(installLabel.Attribute("text")?.Value, Is.EqualTo("Update Now"));
        Assert.That(installLabel.Attribute("font-size")?.Value, Is.EqualTo("3.36"));
        Assert.That(installLabel.Parent?.Attribute("hover-hint"), Is.Not.Null);

        System.Xml.Linq.XElement ignore = markup.Descendants().Single(e => e.Attribute("id")?.Value == "update-banner-ignore-label");
        Assert.That(ignore.Name.LocalName, Is.EqualTo("text"));
        Assert.That(ignore.Attribute("text")?.Value, Is.EqualTo("Don't remind me"));
        Assert.That(ignore.Attribute("font-size")?.Value, Is.EqualTo("2.8"));
        Assert.That(ignore.Attribute("on-click"), Is.Null, "The custom ignore button wires its click directly rather than through BSML.");

        System.Xml.Linq.XElement close = markup.Descendants().Single(e => e.Attribute("id")?.Value == "update-banner-close-label");
        Assert.That(close.Name.LocalName, Is.EqualTo("text"));
        Assert.That(close.Attribute("text")?.Value, Is.EqualTo("X"));
        Assert.That(close.Attribute("font-size")?.Value, Is.EqualTo("3.2"));
        Assert.That(close.Attribute("on-click"), Is.Null, "The custom close button wires its click directly rather than through BSML.");

        Type controller = ProductionType("UpdateMenuButton");
        Assert.That(UiActionExists(controller, "open-releases"), Is.True, "The banner host must expose open-releases.");
        Assert.That(UiActionExists(controller, "ignore-update"), Is.False, "The custom ignore button must not rely on a BSML action.");
        Assert.That(UiActionExists(controller, "dismiss-update"), Is.False, "The custom close button must not rely on a BSML action.");
        Assert.That(MethodExists(controller, "IgnoreUpdateClicked"), Is.True, "The custom ignore button must keep its click handler.");
        Assert.That(MethodExists(controller, "DismissUpdateClicked"), Is.True, "The custom close button must keep its click handler.");
        Assert.That(UiObjectBindingExists(controller, "_ignoreLabelObject", "update-banner-ignore-label"), Is.True, "The ignore label binding must exist.");
        Assert.That(UiObjectBindingExists(controller, "_closeLabelObject", "update-banner-close-label"), Is.True, "The close label binding must exist.");
    }

    [Test]
    public async Task UpdateBannerSurvivesViewControllerSwapsInsideOneMenuContext()
    {
        int requests = 0;
        List<bool> shown = new();
        List<string> opened = new();
        object presenter = CreatePresenter(
            CreateChecker(() =>
            {
                requests++;
                return Task.FromResult(Release().ToString());
            }),
            shown.Add,
            opened.Add);
        object lifecycle = FormatterServices.GetUninitializedObject(ProductionType("UpdateBannerLifecycle"));
        InvokeBanner(lifecycle, "Initialize", presenter, null!);

        InvokeBanner(lifecycle, "OnEnable");
        await InitializeBanner(presenter);
        Assert.That(shown, Is.EqualTo(new[] { true }), "Menu activation with an available update must show the banner.");

        OpenBannerReleases(presenter);
        Assert.That(opened, Is.EqualTo(new[] { "https://github.com/EklipZgit/BeatSaberChromaGLS/releases" }), "The banner must stay clickable while another view controller replaces the main menu.");
        Assert.That(shown, Is.EqualTo(new[] { true }), "A view-controller swap inside one menu context must not hide the banner.");

        InvokeBanner(lifecycle, "OnDisable");
        Assert.That(shown, Is.EqualTo(new[] { true, false }), "Gameplay or menu-scene deactivation must hide the banner once.");
        InvokeBanner(lifecycle, "OnEnable");
        Assert.That(shown, Is.EqualTo(new[] { true, false, true }), "Returning to the menu must re-show the same banner.");
        Assert.That(requests, Is.EqualTo(1), "Menu re-entry must reuse the cached startup request.");
    }

    [Test]
    public void UpdateBannerPulseIntensityStaysBoundedAndKeepsPulsing()
    {
        MethodInfo evaluate = ProductionType("UpdateBannerPulse")
            .GetMethod("EvaluatePulseIntensity", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!;
        float lowest = float.MaxValue;
        float highest = float.MinValue;
        for (int i = 0; i < 200; i++)
        {
            float intensity = (float)evaluate.Invoke(null, new object[] { i * 0.037f })!;
            Assert.That(intensity, Is.InRange(0.4f, 1f), "The border pulse must stay inside its authored intensity range.");
            lowest = Math.Min(lowest, intensity);
            highest = Math.Max(highest, intensity);
        }

        Assert.That(highest - lowest, Is.GreaterThan(0.3f), "The border intensity must visibly pulse rather than sit at a constant value.");
    }

    private static void InvokeBanner(object target, string method, params object[] arguments)
    {
        target.GetType()
            .GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!
            .Invoke(target, arguments);
    }

    private static object CreatePresenter(
        object checker,
        Action<bool> setVisible,
        Action<string> openUrl,
        Action<bool>? setPatchNotesVisible = null,
        Func<string>? getIgnoredVersion = null,
        Action<string>? setIgnoredVersion = null)
    {
        Type presenterType = ProductionType("UpdateBannerPresenter");
        ConstructorInfo constructor = presenterType.GetConstructors().Single();
        return constructor.Invoke(new object?[]
        {
            checker,
            setVisible,
            openUrl,
            setPatchNotesVisible,
            getIgnoredVersion,
            setIgnoredVersion,
        });
    }

    private static void IgnoreBannerUpdate(object presenter)
    {
        presenter.GetType()
            .GetMethod("IgnoreCurrentVersion", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!
            .Invoke(presenter, null);
    }

    private static void SetBannerHovered(object presenter, bool hovered)
    {
        presenter.GetType()
            .GetMethod("SetBannerHovered", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!
            .Invoke(presenter, new object[] { hovered });
    }

    private static void DismissBannerForSession(object presenter)
    {
        presenter.GetType()
            .GetMethod("DismissForSession", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!
            .Invoke(presenter, null);
    }

    private static object? BannerProperty(object presenter, string name)
    {
        return presenter.GetType()
            .GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!
            .GetValue(presenter);
    }

    private static object NewConfig()
    {
        return Activator.CreateInstance(PluginType("ChromaGLS.Settings.Config"), nonPublic: true)!;
    }

    private static object CreateUninitializedSettingsUi(object checker)
    {
        Type settingsType = PluginType("ChromaGLS.Settings.ChromaGLSSettingsUI");
        object settings = FormatterServices.GetUninitializedObject(settingsType);
        settingsType.GetField("_updateCheck", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(settings, checker);
        return settings;
    }

    private static Task InitializeSettingsUpdateButton(object settings)
    {
        return (Task)settings.GetType()
            .GetMethod("InitializePluginUpdateButtonAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(settings, null)!;
    }

    private static object? SettingsProperty(object settings, string name)
    {
        return settings.GetType()
            .GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!
            .GetValue(settings);
    }

    private static bool UiActionExists(Type controller, string action)
    {
        return controller
            .GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
            .Any(method => method.GetCustomAttributesData().Any(
                attribute => attribute.AttributeType.Name == "UIAction"
                    && Equals(attribute.ConstructorArguments.FirstOrDefault().Value, action)));
    }

    private static bool UiObjectBindingExists(Type controller, string fieldName, string objectId)
    {
        FieldInfo? field = controller.GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        return field != null && field.GetCustomAttributesData().Any(
            attribute => attribute.AttributeType.Name == "UIObject"
                && Equals(attribute.ConstructorArguments.FirstOrDefault().Value, objectId));
    }

    private static bool MethodExists(Type controller, string name)
    {
        return controller.GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public) != null;
    }

    private static Type PluginType(string fullName)
    {
        Type? type = Assembly.Load("ChromaGLS").GetType(fullName);
        Assert.That(type, Is.Not.Null, fullName + " must exist in the plugin assembly.");
        return type!;
    }

    private static Task InitializeBanner(object presenter)
    {
        return (Task)presenter.GetType().GetMethod("InitializeAsync")!.Invoke(presenter, null)!;
    }

    private static void SetBannerMenuActive(object presenter, bool active)
    {
        presenter.GetType()
            .GetMethod("SetMainMenuActive", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!
            .Invoke(presenter, new object[] { active });
    }

    private static void OpenBannerReleases(object presenter)
    {
        presenter.GetType()
            .GetMethod("OpenReleases", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!
            .Invoke(presenter, null);
    }

    private static void DisposeBanner(object presenter)
    {
        ((IDisposable)presenter).Dispose();
    }

    private static string BannerVersionText(object presenter)
    {
        return (string)presenter.GetType()
            .GetProperty("VersionText", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!
            .GetValue(presenter)!;
    }

    private static JObject Release()
    {
        return JObject.Parse(@"{
            'tag_name': 'v2026-08-31-1.0.3',
            'html_url': 'https://github.com/EklipZgit/BeatSaberChromaGLS/releases/tag/v2026-08-31-1.0.3',
            'draft': false,
            'prerelease': false,
            'assets': [
                { 'name': 'ChromaGLS-1.0.3+1.42.1-bs1.42.1-dcc0ec1.zip' },
                { 'name': 'ChromaGLS-1.0.3-bs1.34.2.zip' },
                { 'name': 'ChromaGLS-1.0.3+1.37.1-bs1.37.1-dcc0ec1.zip' }
            ]
        }");
    }

    private static object? Evaluate(JObject release, string installedVersion, string gameVersion, bool debugBuild)
    {
        return ProductionType("AvailablePluginUpdate").GetMethod("Evaluate")!.Invoke(null, new object[]
        {
            release, installedVersion, gameVersion, debugBuild,
        });
    }

    private static MemoryStream MakeUpdateArchive(byte[] plugin)
    {
        MemoryStream output = new();
        using (ZipArchive archive = new(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            archive.CreateEntry("Plugins/Extra.dll");
            using Stream entry = archive.CreateEntry("Plugins/ChromaGLS.dll", System.IO.Compression.CompressionLevel.NoCompression).Open();
            entry.Write(plugin, 0, plugin.Length);
        }

        output.Position = 0;
        return output;
    }

    private static void StageUpdateArchive(Stream archive, string gameDirectory, string? digest)
    {
        ProductionType("PluginUpdateInstaller")
            .GetMethod("StageArchive", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, new object?[] { archive, gameDirectory, digest });
    }

    private static object CreateUpdateInstaller()
    {
        return Activator.CreateInstance(
            ProductionType("PluginUpdateInstaller"),
            BindingFlags.Instance | BindingFlags.NonPublic,
            binder: null,
            args: new object[] { Path.GetTempPath() },
            culture: null)!;
    }

    private static Task ReadUpdateDownload(object installer, Stream source, MemoryStream archive, long? size)
    {
        return (Task)installer.GetType().GetMethod("ReadDownloadAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(installer, new object?[] { source, archive, size, CancellationToken.None })!;
    }

    private static object? InstallerProperty(object installer, string name)
        => installer.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(installer);

    private sealed class ChunkedDownload : MemoryStream
    {
        private readonly Action _beforeRead;

        internal ChunkedDownload(byte[] payload, Action beforeRead)
            : base(payload)
        {
            _beforeRead = beforeRead;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            _beforeRead();
            return base.ReadAsync(buffer, offset, Math.Min(2, count), cancellationToken);
        }
    }

    private static object CreateChecker(Func<Task<string>> fetch)
    {
        return Activator.CreateInstance(ProductionType("StartupUpdateCheck"), fetch, "1.0.2", "1.37.1", false)!;
    }

    private static Task Check(object checker)
    {
        return (Task)checker.GetType().GetMethod("CheckOnceAsync")!.Invoke(checker, null)!;
    }

    private static object? Property(object instance, string name)
    {
        return instance.GetType().GetProperty(name)!.GetValue(instance);
    }

    private static Type ProductionType(string name)
    {
        Type? type = Assembly.Load("ChromaGLS").GetType("ChromaGLS.Updates." + name);
        Assert.That(type, Is.Not.Null, "The startup update check must be implemented in the plugin.");
        return type!;
    }
}

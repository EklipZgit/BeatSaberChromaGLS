using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Zenject;

namespace ChromaGLS.Tests
{
    // Exercises the optional reflection-pack manifest, release resolver, installer, service,
    // consent flow, and UI seams without Unity objects or real HTTP.
    [TestFixture]
    [NonParallelizable]
    internal sealed class FerrofluidReflectionPackTests
    {
        private const string CurrentSchemaVersionJson = "\"1.0.1\"";
        private static readonly Assembly Plugin = Assembly.Load("ChromaGLS");
        private static readonly Type Service = Plugin.GetType("ChromaGLS.Settings.FerrofluidReflectionPackService", true)!;
        private static readonly Type State = Service.GetNestedType("PackState", BindingFlags.NonPublic)!;
        private static readonly Type ConfigType = Plugin.GetType("ChromaGLS.Settings.Config", true)!;
        private static readonly Type QualityEnum = Plugin.GetType("ChromaGLS.Settings.ReflectionQuality", true)!;
        private static readonly Type OwnerType = Plugin.GetType("ChromaGLS.Settings.ParabolicFloorLight", true)!;
        private static readonly Type ManifestType = Plugin.GetType("ChromaGLS.Settings.FerrofluidReflectionPackManifest", true)!;
        private static readonly Type ResolverType = Plugin.GetType("ChromaGLS.Settings.FerrofluidReflectionPackReleaseResolver", true)!;
        private static readonly PropertyInfo StateProp = Service.GetProperty("State", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!;
        private static readonly PropertyInfo DeclinedProp = ConfigType.GetProperty("FerrofluidReflectionMapsDeclined")!;
        private static readonly PropertyInfo DeclinedUpdateProp = ConfigType.GetProperty("DeclinedReflectionPackUpdateVersion")!;
        private static readonly PropertyInfo QualityProp = ConfigType.GetProperty("ReflectionsQuality")!;
        private static readonly byte[] Payload = { 0, 1, 2, 3 };
        private static readonly byte[] UpdatedPayload = { 4, 5, 6, 7 };
        private static readonly List<string> Dirs = new();
        private static readonly List<IDisposable> Services = new();
        private static readonly ConditionalWeakTable<object, Func<int>> PromptCounters = new();

        [TearDown]
        public void Cleanup()
        {
            foreach (IDisposable service in Services)
                service.Dispose();
            Services.Clear();
            foreach (string dir in Dirs)
            {
                if (Directory.Exists(dir))
                    Directory.Delete(dir, true);
            }

            Dirs.Clear();
        }

        [Test]
        public void CompiledPluginDoesNotEmbedReflectionDescriptor()
        {
            using Stream? stream = Plugin.GetManifestResourceStream("ChromaGLS.Settings.ferrofluid-reflections-pack.json");
            Assert.IsNull(stream, "the core plugin must discover reflection packs dynamically instead of embedding a release descriptor");
        }

        [Test]
        public void ManifestValidationRejectsIncompatibleSchemaBadVersionsAndMissingDownload()
        {
            string valid = ManifestJson("1.0.0", Payload, "https://example.invalid/pack.bundle");
            Assert.NotNull(ParseManifest(valid, requireDownloadUrl: true), "valid schema 1.0.1 descriptor must parse");
            string future = ManifestJson("1.0.0", Payload, "https://example.invalid/pack.bundle", schemaVersionJson: "\"1.0.2\"");
            Assert.IsNull(ParseManifest(future, requireDownloadUrl: true), "future schemas must be skipped");
            Assert.IsNull(ParseManifest(valid.Replace("\"version\":\"1.0.0\"", "\"version\":\"01.0.0\""), requireDownloadUrl: true), "leading-zero versions are not SemVer");
            Assert.IsNull(ParseManifest(valid.Replace("\"version\":\"1.0.0\"", "\"version\":\"1.0\""), requireDownloadUrl: true), "versions must have exactly three parts");
            Assert.IsNull(ParseManifest(ManifestJson("1.0.0", Payload, string.Empty), requireDownloadUrl: true), "release descriptors require a bundle download URL");
            Assert.NotNull(ParseManifest(ManifestJson("1.0.0", Payload, string.Empty), requireDownloadUrl: false), "installed local descriptors may omit a download URL");
        }

        [Test]
        public void InitializeWithoutInstalledPackMakesNoHttp()
        {
            object config = NewConfig();
            GitHubHandler handler = new();
            string? path = "sentinel";
            object service = CreateService(config, value => path = value, handler, TempDir());
            Initialize(service);
            Assert.AreEqual("Missing", StateName(service));
            Assert.AreEqual("sentinel", path, "no path may be assigned while the pack is absent");
            Assert.AreEqual(0, handler.CallCount(), "startup must not use HTTP before a valid installed pack exists");
        }

        [Test]
        public void FirstTimeDownloadDiscoversHighestCompatibleReleaseAndInstallsAtomically()
        {
            object config = NewConfig();
            GitHubHandler handler = new();
            string dir = TempDir();
            string low = AddRelease(handler, "1.0.0", Payload);
            string high = AddRelease(handler, "2.0.0", UpdatedPayload);
            string draft = AddRelease(handler, "3.0.0", Payload, draft: true);
            string prerelease = AddRelease(handler, "4.0.0", Payload, prerelease: true);
            MapReleaseFeed(handler, low, prerelease, high, EmptyReleaseEntry("v9.9.9"), draft);
            string? path = null;
            object service = CreateService(config, value => path = value, handler, dir);
            Task<bool> download = Download(service);
            download.Wait();
            Assert.IsTrue(download.Result);
            Assert.AreEqual("Ready", StateName(service));
            Assert.AreEqual("2.0.0", ManifestValue(InstalledManifest(service), "Version"), "the highest valid SemVer must win even when the feed is out of order");
            Assert.AreEqual(Path.Combine(dir, AssetName(UpdatedPayload)), path);
            Assert.IsTrue(File.Exists(path!));
            string installedJson = File.ReadAllText(Path.Combine(dir, "installed-reflection-pack.json"));
            StringAssert.Contains("\"localBuild\": false", installedJson);
            StringAssert.Contains("\"version\": \"2.0.0\"", installedJson);
            Assert.AreEqual(2, Directory.GetFiles(dir).Length, "installation must leave exactly the bundle and installed descriptor");
            Assert.AreEqual(3, handler.CallCount(), "first download should fetch the release list, selected descriptor, and bundle only");
        }

        [Test]
        public void ReleaseResolverSkipsIncompatibleSchemaAndFallsBack()
        {
            GitHubHandler handler = new();
            string future = AddRelease(handler, "2.0.0", UpdatedPayload, schemaVersionJson: "\"1.0.2\"");
            string compatible = AddRelease(handler, "1.5.0", Payload);
            MapReleaseFeed(handler, future, compatible);
            object? manifest = FetchManifest(handler);
            Assert.NotNull(manifest);
            Assert.AreEqual("1.5.0", ManifestValue(manifest, "Version"));
            Assert.AreEqual(3, handler.CallCount(), "the resolver should inspect the incompatible descriptor before falling back");
        }

        [Test]
        public void LocalPackDoesNotOfferLegacyPublishedSchemaAsAnUpdate()
        {
            GitHubHandler handler = new();
            string dir = TempDir();
            string path = WriteInstalled(dir, "1.0.1", UpdatedPayload, isLocalBuild: true);
            MapReleaseFeed(handler, AddRelease(handler, "1.0.0", Payload, schemaVersionJson: "1"));
            string? activePath = null;
            object service = CreateService(NewConfig(), value => activePath = value, handler, dir);
            Initialize(service);

            Assert.IsNull(CheckForUpdate(service));
            Assert.IsFalse(HasUpdate(service));
            Assert.AreEqual("Ready", StateName(service));
            Assert.AreEqual(path, activePath);
            Assert.AreEqual(1, handler.CountUrl(DescriptorUrl("1.0.0", Payload)));
        }

        [Test]
        public void ReleaseResolverFallsBackWhenHighestDescriptorRequestFails()
        {
            GitHubHandler handler = new();
            string broken = AddRelease(handler, "2.0.0", UpdatedPayload);
            string compatible = AddRelease(handler, "1.5.0", Payload);
            handler.MapStatus(DescriptorUrl("2.0.0", UpdatedPayload), HttpStatusCode.NotFound);
            MapReleaseFeed(handler, broken, compatible);
            object? manifest = FetchManifest(handler);
            Assert.NotNull(manifest);
            Assert.AreEqual("1.5.0", ManifestValue(manifest, "Version"), "a broken highest descriptor asset must not abort lower compatible releases");
            Assert.AreEqual(1, handler.CountUrl(DescriptorUrl("2.0.0", UpdatedPayload)));
            Assert.AreEqual(1, handler.CountUrl(DescriptorUrl("1.5.0", Payload)));
            Assert.AreEqual(3, handler.CallCount(), "fallback should fetch the release list and both candidate descriptors only");
        }

        [Test]
        public void ReleaseResolverRejectsTagVersionMismatch()
        {
            GitHubHandler handler = new();
            MapReleaseFeed(handler, AddRelease(handler, "1.2.3", Payload, manifestVersion: "1.2.4"));
            Assert.IsNull(FetchManifest(handler));
        }

        [Test]
        public void ReleaseResolverRejectsMissingBundleAsset()
        {
            GitHubHandler handler = new();
            MapReleaseFeed(handler, AddRelease(handler, "1.2.3", Payload, includeBundleAsset: false));
            Assert.IsNull(FetchManifest(handler));
        }

        [Test]
        public void SameVersionInstalledPackHasNoUpdateAndReadyDownloadUsesNoHttp()
        {
            object config = NewConfig();
            GitHubHandler handler = new();
            string dir = TempDir();
            WriteInstalled(dir, "1.0.0", Payload, isLocalBuild: false);
            MapReleaseFeed(handler, AddRelease(handler, "1.0.0", Payload));
            object service = CreateService(config, _ => { }, handler, dir);
            Initialize(service);
            Assert.AreEqual("Ready", StateName(service));
            Assert.IsNull(CheckForUpdate(service));
            Assert.IsFalse(HasUpdate(service));
            NotifyRequest(service);
            Assert.IsFalse(Offer(service), "same-version packs must not prompt");
            int calls = handler.CallCount();
            Task<bool> download = Download(service);
            download.Wait();
            Assert.IsTrue(download.Result);
            Assert.AreEqual(calls, handler.CallCount(), "ready without an update must return without another HTTP request");
        }

        [Test]
        public void ServiceCallbacksReturnToCallingSynchronizationContext()
        {
            object config = NewConfig();
            GitHubHandler handler = new();
            handler.RespondOnThreadPool = true;
            string dir = TempDir();
            WriteInstalled(dir, "1.0.0", Payload, isLocalBuild: false);
            MapReleaseFeed(handler, AddRelease(handler, "1.1.0", UpdatedPayload));
            SynchronizationContext? previous = SynchronizationContext.Current;
            QueuedSynchronizationContext syncContext = new();
            SynchronizationContext.SetSynchronizationContext(syncContext);
            try
            {
                int ownerThread = Thread.CurrentThread.ManagedThreadId;
                object threadSync = new();
                List<int> callbackThreads = new();
                List<int> statusThreads = new();
                string? callbackPath = null;
                void Record(List<int> target)
                {
                    lock (threadSync)
                        target.Add(Thread.CurrentThread.ManagedThreadId);
                }

                object service = CreateService(
                    config,
                    value =>
                    {
                        callbackPath = value;
                        Record(callbackThreads);
                    },
                    handler,
                    dir);
                EventInfo statusChanged = Service.GetEvent("StatusChanged", BindingFlags.Instance | BindingFlags.NonPublic)!;
                statusChanged.GetAddMethod(true)!.Invoke(service, new object[] { (Action)(() => Record(statusThreads)) });

                Task initialize = (Task)Service.GetMethod("InitializeAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(service, null)!;
                syncContext.PumpUntilCompleted(initialize);
                FieldInfo updateField = Service.GetField("_updateCheckTask", BindingFlags.Instance | BindingFlags.NonPublic)!;
                Task? startupUpdate = (Task?)updateField.GetValue(service);
                Assert.NotNull(startupUpdate, "an installed pack must start the background update check");
                syncContext.PumpUntilCompleted(startupUpdate!);
                Assert.IsTrue(HasUpdate(service));
                Assert.IsNotEmpty(statusThreads, "startup update discovery must notify listeners");
                foreach (int thread in statusThreads)
                    Assert.AreEqual(ownerThread, thread, "startup update notifications must resume on the calling synchronization context");

                callbackThreads.Clear();
                statusThreads.Clear();
                Task<bool> download = Download(service);
                syncContext.PumpUntilCompleted(download);
                Assert.IsTrue(download.Result);
                Assert.AreEqual(Path.Combine(dir, AssetName(UpdatedPayload)), callbackPath);
                Assert.IsNotEmpty(callbackThreads, "download completion must invoke the reflection path callback");
                Assert.IsNotEmpty(statusThreads, "download completion must notify listeners");
                foreach (int thread in callbackThreads)
                    Assert.AreEqual(ownerThread, thread, "the reflection path callback must resume on the calling synchronization context");
                foreach (int thread in statusThreads)
                    Assert.AreEqual(ownerThread, thread, "download notifications must resume on the calling synchronization context");
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(previous);
            }
        }

        [Test]
        public void NewerGitHubVersionProducesUpdateAndPromptsOnce()
        {
            object config = NewConfig();
            GitHubHandler handler = new();
            string dir = TempDir();
            WriteInstalled(dir, "1.0.0", Payload, isLocalBuild: false);
            MapReleaseFeed(handler, AddRelease(handler, "1.1.0", UpdatedPayload));
            object service = CreateService(config, _ => { }, handler, dir);
            Initialize(service);
            Assert.NotNull(CheckForUpdate(service));
            Assert.IsTrue(HasUpdate(service));
            Assert.IsTrue(NeedsDownload(service), "an available update must expose the download entry point");
            NotifyRequest(service);
            Assert.IsTrue(Offer(service));
            Assert.IsFalse(Offer(service), "the update offer is consumed once per session");
            Assert.AreEqual("Ready", StateName(service));
        }

        [Test]
        public void DecliningGitHubUpdateKeepsInstalledPackQualityAndPersistsVersion()
        {
            object config = NewConfig();
            QualityProp.SetValue(config, Enum.Parse(QualityEnum, "High"));
            GitHubHandler handler = new();
            string dir = TempDir();
            string oldPath = WriteInstalled(dir, "1.0.0", Payload, isLocalBuild: false);
            MapReleaseFeed(handler, AddRelease(handler, "1.1.0", UpdatedPayload));
            object service = CreateService(config, _ => { }, handler, dir);
            Initialize(service);
            Assert.NotNull(CheckForUpdate(service));
            NotifyRequest(service);
            Assert.IsTrue(Offer(service));
            Decline(service);
            Assert.AreEqual("Ready", StateName(service));
            Assert.IsTrue(HasUpdate(service), "decline suppresses the prompt but does not erase the known update");
            Assert.AreEqual("High", QualityProp.GetValue(config)!.ToString());
            Assert.AreEqual("1.1.0", DeclinedUpdateProp.GetValue(config));
            Assert.IsFalse((bool)DeclinedProp.GetValue(config)!, "update decline must not mark the initial download declined");
            Assert.IsTrue(File.Exists(oldPath));
        }

        [Test]
        public void DeclinedUpdateSuppressesSameVersionButPromptsForNewerVersion()
        {
            object config = NewConfig();
            DeclinedUpdateProp.SetValue(config, "1.1.0");
            GitHubHandler handler = new();
            string dir = TempDir();
            WriteInstalled(dir, "1.0.0", Payload, isLocalBuild: false);
            MapReleaseFeed(handler, AddRelease(handler, "1.1.0", UpdatedPayload));
            object service = CreateService(config, _ => { }, handler, dir);
            Initialize(service);
            Assert.NotNull(CheckForUpdate(service));
            NotifyRequest(service);
            Assert.IsFalse(Offer(service), "the persisted decline suppresses only the same update version");

            object newerConfig = NewConfig();
            DeclinedUpdateProp.SetValue(newerConfig, "1.1.0");
            GitHubHandler newerHandler = new();
            string newerDir = TempDir();
            WriteInstalled(newerDir, "1.0.0", Payload, isLocalBuild: false);
            MapReleaseFeed(newerHandler, AddRelease(newerHandler, "1.2.0", UpdatedPayload));
            object newerService = CreateService(newerConfig, _ => { }, newerHandler, newerDir);
            Initialize(newerService);
            Assert.NotNull(CheckForUpdate(newerService));
            NotifyRequest(newerService);
            Assert.IsTrue(Offer(newerService), "a newer version must prompt even when an older update was declined");
        }

        [Test]
        public void LocalBuildLoadsImmediatelyAndDifferentGitHubHashIsAnUpdate()
        {
            object config = NewConfig();
            GitHubHandler handler = new();
            string dir = TempDir();
            string localPath = WriteInstalled(dir, "1.0.0", Payload, isLocalBuild: true);
            MapReleaseFeed(handler, AddRelease(handler, "1.0.0", UpdatedPayload));
            string? callbackPath = null;
            object service = CreateService(config, value => callbackPath = value, handler, dir);
            Initialize(service);
            Assert.AreEqual("Ready", StateName(service));
            Assert.AreEqual(localPath, callbackPath, "the local pack must activate before the background GitHub check completes");
            Assert.IsTrue((bool)Property(service, "IsLocalBuildInstalled")!);
            Assert.NotNull(CheckForUpdate(service));
            Assert.IsTrue(HasUpdate(service), "same version with different content still updates a local build");
        }

        [Test]
        public void DecliningLocalUpdateKeepsLocalPackAndDoesNotPersistSuppression()
        {
            object config = NewConfig();
            QualityProp.SetValue(config, Enum.Parse(QualityEnum, "High"));
            GitHubHandler handler = new();
            string dir = TempDir();
            string localPath = WriteInstalled(dir, "1.0.0", Payload, isLocalBuild: true);
            MapReleaseFeed(handler, AddRelease(handler, "1.0.0", UpdatedPayload));
            object service = CreateService(config, _ => { }, handler, dir);
            Initialize(service);
            Assert.NotNull(CheckForUpdate(service));
            NotifyRequest(service);
            Assert.IsTrue(Offer(service));
            Decline(service);
            Assert.AreEqual("Ready", StateName(service));
            Assert.IsTrue((bool)Property(service, "IsLocalBuildInstalled")!);
            Assert.AreEqual("High", QualityProp.GetValue(config)!.ToString());
            Assert.AreEqual(string.Empty, DeclinedUpdateProp.GetValue(config));
            Assert.IsFalse((bool)DeclinedProp.GetValue(config)!);
            Assert.IsTrue(File.Exists(localPath));

            object nextConfig = NewConfig();
            object nextSession = CreateService(nextConfig, _ => { }, handler, dir);
            Initialize(nextSession);
            Assert.NotNull(CheckForUpdate(nextSession));
            NotifyRequest(nextSession);
            Assert.IsTrue(Offer(nextSession), "local-build update decline must not suppress the next session");
        }

        [Test]
        public void AcceptingLocalUpdateInstallsGitHubPackAndRemovesOldLocalBundle()
        {
            object config = NewConfig();
            GitHubHandler handler = new();
            string dir = TempDir();
            string localPath = WriteInstalled(dir, "1.0.0", Payload, isLocalBuild: true);
            MapReleaseFeed(handler, AddRelease(handler, "1.0.0", UpdatedPayload));
            string? callbackPath = null;
            object service = CreateService(config, value => callbackPath = value, handler, dir);
            Initialize(service);
            Assert.NotNull(CheckForUpdate(service));
            Task<bool> download = Download(service);
            download.Wait();
            string? error = (string?)Property(service, "LastError");
            Assert.IsTrue(download.Result, "update download failed: " + (error ?? "unknown"));
            string releasePath = Path.Combine(dir, AssetName(UpdatedPayload));
            Assert.AreEqual(releasePath, callbackPath);
            Assert.IsTrue(File.Exists(releasePath));
            Assert.IsFalse(File.Exists(localPath), "the superseded local bundle must be removed after activation");
            Assert.IsFalse(HasUpdate(service));
            Assert.IsFalse((bool)Property(service, "IsLocalBuildInstalled")!);
            string installedJson = File.ReadAllText(Path.Combine(dir, "installed-reflection-pack.json"));
            StringAssert.Contains("\"localBuild\": false", installedJson);
        }

        [Test]
        public void UpdateHttpFailurePreservesInstalledPackAndUpdateOffer()
        {
            object config = NewConfig();
            QualityProp.SetValue(config, Enum.Parse(QualityEnum, "High"));
            GitHubHandler handler = new();
            string dir = TempDir();
            string oldPath = WriteInstalled(dir, "1.0.0", Payload, isLocalBuild: false);
            string entry = AddRelease(handler, "1.1.0", UpdatedPayload);
            handler.MapStatus(BundleUrl("1.1.0", UpdatedPayload), HttpStatusCode.InternalServerError);
            MapReleaseFeed(handler, entry);
            object service = CreateService(config, _ => { }, handler, dir);
            Initialize(service);
            Assert.NotNull(CheckForUpdate(service));
            Task<bool> download = Download(service);
            download.Wait();
            Assert.IsFalse(download.Result);
            Assert.AreEqual("Ready", StateName(service));
            Assert.IsTrue(HasUpdate(service));
            Assert.AreEqual("High", QualityProp.GetValue(config)!.ToString());
            Assert.IsTrue(File.Exists(oldPath));
            Assert.IsFalse(File.Exists(Path.Combine(dir, AssetName(UpdatedPayload))));
            CollectionAssert.IsEmpty(Directory.GetFiles(dir, "*.part-*"));
            Assert.IsFalse(string.IsNullOrEmpty((string?)Property(service, "LastError")));
        }

        [Test]
        public void UpdateWrongHashPreservesInstalledPackAndCleansPartial()
        {
            object config = NewConfig();
            GitHubHandler handler = new();
            string dir = TempDir();
            string oldPath = WriteInstalled(dir, "1.0.0", Payload, isLocalBuild: false);
            MapReleaseFeed(handler, AddRelease(handler, "1.1.0", UpdatedPayload, servedBytes: new byte[] { 9, 9, 9, 9 }));
            object service = CreateService(config, _ => { }, handler, dir);
            Initialize(service);
            Assert.NotNull(CheckForUpdate(service));
            Task<bool> download = Download(service);
            download.Wait();
            Assert.IsFalse(download.Result);
            Assert.AreEqual("Ready", StateName(service));
            Assert.IsTrue(HasUpdate(service));
            Assert.IsTrue(File.Exists(oldPath));
            CollectionAssert.IsEmpty(Directory.GetFiles(dir, "*.part-*"));
        }

        [Test]
        public void UpdateCancellationPreservesInstalledPackAndCleansPartial()
        {
            object config = NewConfig();
            QualityProp.SetValue(config, Enum.Parse(QualityEnum, "High"));
            GitHubHandler handler = new();
            string dir = TempDir();
            string oldPath = WriteInstalled(dir, "1.0.0", Payload, isLocalBuild: false);
            string entry = AddRelease(handler, "1.1.0", UpdatedPayload);
            BlockingBody body = handler.MapBlockingBytes(BundleUrl("1.1.0", UpdatedPayload), UpdatedPayload);
            MapReleaseFeed(handler, entry);
            object service = CreateService(config, _ => { }, handler, dir);
            Initialize(service);
            Assert.NotNull(CheckForUpdate(service));
            Task<bool> download = Download(service);
            Assert.IsTrue(body.ReadBlocked.Task.Wait(TimeSpan.FromSeconds(5)), "download must reach the blocking bundle stream");
            CancelDownload(service);
            download.Wait();
            Assert.IsFalse(download.Result);
            Assert.AreEqual("Ready", StateName(service));
            Assert.IsTrue(HasUpdate(service));
            Assert.AreEqual("High", QualityProp.GetValue(config)!.ToString());
            Assert.IsTrue(File.Exists(oldPath));
            CollectionAssert.IsEmpty(Directory.GetFiles(dir, "*.part-*"));
            Assert.IsNull(Property(service, "LastError"), "cancellation is not an error");
        }

        [Test]
        public void OfflineStartupUpdateCheckKeepsInstalledPackReadyWithoutUpdate()
        {
            object config = NewConfig();
            GitHubHandler handler = new();
            string dir = TempDir();
            string oldPath = WriteInstalled(dir, "1.0.0", Payload, isLocalBuild: false);
            string? callbackPath = null;
            object service = CreateService(config, value => callbackPath = value, handler, dir);
            Initialize(service);
            Assert.IsNull(CheckForUpdate(service));
            Assert.AreEqual("Ready", StateName(service));
            Assert.IsFalse(HasUpdate(service));
            Assert.AreEqual(oldPath, callbackPath);
            Assert.IsNull(Property(service, "LastError"));
        }

        [Test]
        public void FirstTimeWrongHashFailsAndCleansPartial()
        {
            object config = NewConfig();
            GitHubHandler handler = new();
            string dir = TempDir();
            MapReleaseFeed(handler, AddRelease(handler, "1.0.0", Payload, servedBytes: new byte[] { 9, 9, 9, 9 }));
            string? path = null;
            object service = CreateService(config, value => path = value, handler, dir);
            Task<bool> download = Download(service);
            download.Wait();
            Assert.IsFalse(download.Result);
            Assert.IsNull(path);
            Assert.AreEqual("Failed", StateName(service));
            Assert.IsTrue(NeedsDownload(service));
            CollectionAssert.IsEmpty(Directory.GetFiles(dir));
        }

        [Test]
        public void FirstTimeHttpNotFoundLeavesNothingInstalled()
        {
            object config = NewConfig();
            GitHubHandler handler = new();
            string dir = TempDir();
            string entry = AddRelease(handler, "1.0.0", Payload);
            handler.MapStatus(BundleUrl("1.0.0", Payload), HttpStatusCode.NotFound);
            MapReleaseFeed(handler, entry);
            object service = CreateService(config, _ => { }, handler, dir);
            Task<bool> download = Download(service);
            download.Wait();
            Assert.IsFalse(download.Result);
            CollectionAssert.IsEmpty(Directory.GetFiles(dir));
            Assert.AreEqual("Failed", StateName(service));
        }

        [Test]
        public void MismatchedAnnouncedLengthNeverInstalls()
        {
            object config = NewConfig();
            GitHubHandler handler = new();
            string dir = TempDir();
            string entry = AddRelease(handler, "1.0.0", Payload);
            handler.MapBytes(BundleUrl("1.0.0", Payload), Payload, announcedLength: 3);
            MapReleaseFeed(handler, entry);
            object service = CreateService(config, _ => { }, handler, dir);
            Task<bool> download = Download(service);
            download.Wait();
            Assert.IsFalse(download.Result);
            CollectionAssert.IsEmpty(Directory.GetFiles(dir));
        }

        [Test]
        public void ConcurrentDownloadsShareOneBundleRequest()
        {
            object config = NewConfig();
            GitHubHandler handler = new();
            string dir = TempDir();
            string entry = AddRelease(handler, "1.0.0", Payload);
            BlockingBody body = handler.MapBlockingBytes(BundleUrl("1.0.0", Payload), Payload);
            MapReleaseFeed(handler, entry);
            object service = CreateService(config, _ => { }, handler, dir);
            Task<bool> first = Download(service);
            Assert.IsTrue(body.ReadBlocked.Task.Wait(TimeSpan.FromSeconds(5)));
            Task<bool> second = Download(service);
            Assert.AreSame(first, second, "concurrent downloads must share the in-flight task");
            body.Release();
            Task.WaitAll(first, second);
            Assert.IsTrue(first.Result);
            Assert.AreEqual(1, handler.CountUrl(BundleUrl("1.0.0", Payload)));
        }

        [Test]
        public void ManualRetryAfterInitialDeclineClearsPersistedDecline()
        {
            object config = NewConfig();
            DeclinedProp.SetValue(config, true);
            GitHubHandler handler = new();
            MapReleaseFeed(handler, AddRelease(handler, "1.0.0", Payload));
            object service = CreateService(config, _ => { }, handler, TempDir());
            Initialize(service);
            NotifyRequest(service);
            Assert.IsFalse(Offer(service), "a persisted initial decline suppresses only the automatic offer");
            Task<bool> download = Download(service);
            download.Wait();
            Assert.IsTrue(download.Result);
            Assert.IsFalse((bool)DeclinedProp.GetValue(config)!);
        }

        [Test]
        public void AutomaticOfferRequiresRequestAndQualityAndIsConsumedOnce()
        {
            object config = NewConfig();
            QualityProp.SetValue(config, Enum.Parse(QualityEnum, "None"));
            object service = CreateService(config, _ => { }, new GitHubHandler(), TempDir());
            Initialize(service);
            Assert.IsFalse(Offer(service), "startup alone is not a reflection request");
            NotifyRequest(service);
            Assert.IsFalse(Offer(service), "quality None must never offer a download");
            QualityProp.SetValue(config, Enum.Parse(QualityEnum, "Low"));
            Assert.IsTrue(Offer(service));
            Assert.IsFalse(Offer(service), "an automatic offer is consumed once per service lifetime");
        }

        [Test]
        public void DeclineWithoutPackPreservesQualityAndMarksDeclined()
        {
            object config = NewConfig();
            QualityProp.SetValue(config, Enum.Parse(QualityEnum, "High"));
            object service = CreateService(config, _ => { }, new GitHubHandler(), TempDir());
            Initialize(service);
            Decline(service);
            Assert.AreEqual("High", QualityProp.GetValue(config)!.ToString(), "declining the optional captured room pack must not disable procedural menu light reflections");
            Assert.IsTrue((bool)DeclinedProp.GetValue(config)!);
        }

        [Test]
        public void ManualRequestReopensPromptOnEveryAttempt()
        {
            object config = NewConfig();
            object service = CreateService(config, _ => { }, new GitHubHandler(), TempDir());
            Initialize(service);
            HookPrompts(service);
            RequestQuality(service, "Low");
            Assert.AreEqual(1, PromptCount(service));
            Assert.AreEqual("Low", QualityProp.GetValue(config)!.ToString());
            Decline(service);
            Assert.AreEqual("Low", QualityProp.GetValue(config)!.ToString(), "decline must preserve the active procedural reflection quality");
            RequestQuality(service, "High");
            Assert.AreEqual(2, PromptCount(service));
            Assert.AreEqual("High", QualityProp.GetValue(config)!.ToString());
            RequestQuality(service, "None");
            Assert.AreEqual(2, PromptCount(service), "None never prompts");
            Assert.AreEqual("None", QualityProp.GetValue(config)!.ToString());
        }

        [TestCase("Low")]
        [TestCase("High")]
        [TestCase("Ultra")]
        public void RequestedQualityAppliesImmediatelyAndSurvivesDownload(string choice)
        {
            object config = NewConfig();
            GitHubHandler handler = new();
            MapReleaseFeed(handler, AddRelease(handler, "1.0.0", Payload));
            object service = CreateService(config, _ => { }, handler, TempDir());
            Initialize(service);
            RequestQuality(service, choice);
            Assert.AreEqual(choice, QualityProp.GetValue(config)!.ToString(), "manual quality applies immediately for procedural menu light reflections even before the optional pack downloads");
            Task<bool> download = Download(service);
            download.Wait();
            Assert.IsTrue(download.Result);
            Assert.AreEqual(choice, QualityProp.GetValue(config)!.ToString());
        }

        [Test]
        public void RequestNoneDuringDownloadLeavesNoneAfterSuccess()
        {
            object config = NewConfig();
            GitHubHandler handler = new();
            MapReleaseFeed(handler, AddRelease(handler, "1.0.0", Payload));
            object service = CreateService(config, _ => { }, handler, TempDir());
            Initialize(service);
            RequestQuality(service, "High");
            RequestQuality(service, "None");
            Task<bool> download = Download(service);
            download.Wait();
            Assert.IsTrue(download.Result);
            Assert.AreEqual("None", QualityProp.GetValue(config)!.ToString());
        }

        [Test]
        public void ReadyPackAppliesRequestedQualityWithoutPrompt()
        {
            object config = NewConfig();
            GitHubHandler handler = new();
            string dir = TempDir();
            WriteInstalled(dir, "1.0.0", Payload, isLocalBuild: false);
            MapReleaseFeed(handler, AddRelease(handler, "1.0.0", Payload));
            object service = CreateService(config, _ => { }, handler, dir);
            Initialize(service);
            HookPrompts(service);
            RequestQuality(service, "High");
            Assert.AreEqual(0, PromptCount(service), "an installed pack must not ask for consent again");
            Assert.AreEqual("High", QualityProp.GetValue(config)!.ToString());
        }

        [Test]
        public void MenuContainerResolvesTheSameSingleService()
        {
            DiContainer app = new();
            object config = NewConfig();
            object service = CreateService(config, _ => { }, new GitHubHandler(), TempDir());
            app.Bind(ConfigType).FromInstance(config);
            app.Bind(Service).FromInstance(service);
            DiContainer menu = new(app);
            Assert.AreSame(service, menu.Resolve(Service));
            object owner = Activator.CreateInstance(OwnerType, BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { config }, null)!;
            menu.Inject(owner);
            object bound = OwnerType.GetField("_packService", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(owner)!;
            Assert.AreSame(service, bound);
            FieldInfo eventField = Service.GetField("QualityChanged", BindingFlags.Instance | BindingFlags.NonPublic)!;
            Delegate? handler = eventField.GetValue(service) as Delegate;
            Assert.NotNull(handler);
            Assert.IsTrue(handler!.GetInvocationList().Any(d => d.Target == owner));
        }

        [Test]
        public void RequestBeforeInitializePromptsExactlyOnce()
        {
            object config = NewConfig();
            object service = CreateService(config, _ => { }, new GitHubHandler(), TempDir());
            HookPrompts(service);
            RequestQuality(service, "High");
            Initialize(service);
            Assert.AreEqual(1, PromptCount(service));
            Assert.AreEqual("High", QualityProp.GetValue(config)!.ToString());
            RequestQuality(service, "Low");
            Assert.AreEqual(2, PromptCount(service));
        }

        [Test]
        public void DownloadingStateMessageShowsCurrentProgress()
        {
            Type ui = Plugin.GetType("ChromaGLS.Settings.FerrofluidReflectionDownloadUI", true)!;
            object downloading = Enum.Parse(State, "Downloading");
            string message = (string)ui.InvokeMember(
                "DescribeState",
                BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.InvokeMethod,
                null,
                null,
                new object?[] { downloading, null, null, null, 37 })!;
            StringAssert.Contains("37%", message);
        }

        [Test]
        public void UpdateStateMessagesDistinguishGitHubAndLocalBuildUpdates()
        {
            Type ui = Plugin.GetType("ChromaGLS.Settings.FerrofluidReflectionDownloadUI", true)!;
            object? installed = ParseManifest(ManifestJson("1.0.0", Payload, string.Empty, isLocalBuild: true));
            object? update = ParseManifest(ManifestJson("1.1.0", UpdatedPayload, "https://example.invalid/update.bundle"));
            object ready = Enum.Parse(State, "Ready");
            string localMessage = (string)ui.InvokeMember(
                "DescribeState",
                BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.InvokeMethod,
                null,
                null,
                new object?[] { ready, installed, update, null, 0 })!;
            StringAssert.Contains("Reflection maps update available: version 1.1.0.", localMessage);
            object? noUpdate = null;
            string installedLocalMessage = (string)ui.InvokeMember(
                "DescribeState",
                BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.InvokeMethod,
                null,
                null,
                new object?[] { ready, installed, noUpdate, null, 0 })!;
            StringAssert.Contains("Locally built reflection maps installed.", installedLocalMessage);
            string failureMessage = (string)ui.InvokeMember(
                "DescribeState",
                BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.InvokeMethod,
                null,
                null,
                new object?[] { ready, installed, update, "network offline", 0 })!;
            StringAssert.Contains("Update failed", failureMessage);
            StringAssert.Contains("remain active", failureMessage);
        }

        [Test]
        public void NeedsDownloadIsTrueForMissingAndFalseWhileChecking()
        {
            object service = CreateService(NewConfig(), _ => { }, new GitHubHandler(), TempDir());
            Assert.IsFalse(NeedsDownload(service), "checking must stay hidden until verification resolves");
            Initialize(service);
            Assert.AreEqual("Missing", StateName(service));
            Assert.IsTrue(NeedsDownload(service));
        }

        [Test]
        public void StatusChangedFiresThroughInitializeAndDownloadTransitions()
        {
            object config = NewConfig();
            GitHubHandler handler = new();
            MapReleaseFeed(handler, AddRelease(handler, "1.0.0", Payload));
            object service = CreateService(config, _ => { }, handler, TempDir());
            int count = 0;
            EventInfo status = Service.GetEvent("StatusChanged", BindingFlags.Instance | BindingFlags.NonPublic)!;
            status.GetAddMethod(true)!.Invoke(service, new object[] { (Action)(() => count++) });
            Initialize(service);
            int afterInitialize = count;
            Task<bool> download = Download(service);
            download.Wait();
            Assert.Greater(afterInitialize, 0);
            Assert.Greater(count, afterInitialize);
        }

        [Test]
        public void CompiledManifestDeclaresAssetBundleLoadingTools()
        {
            using Stream? stream = Plugin.GetManifestResourceStream("ChromaGLS.manifest") ?? Plugin.GetManifestResourceStream("ChromaGLS.manifest.json");
            Assert.IsNotNull(stream, "compiled plugin manifest resource must exist");
            using StreamReader reader = new(stream!);
            Newtonsoft.Json.Linq.JObject manifest = Newtonsoft.Json.Linq.JObject.Parse(reader.ReadToEnd());
            Newtonsoft.Json.Linq.JObject? dependency = manifest["dependsOn"] as Newtonsoft.Json.Linq.JObject;
            Assert.IsNotNull(dependency, "manifest must declare dependencies");
            string? game = (string?)manifest["gameVersion"];
            string? expected = game switch
            {
                "1.29.1" or "1.44.2" => null,
                "1.34.2" => "^1.1.3",
                "1.37.1" => "^1.1.6",
                "1.40.8" => "^1.1.10",
                _ => "^1.1.13",
            };
            Assert.AreEqual(expected, (string?)dependency!["AssetBundleLoadingTools"], $"{game} must declare the matrix-approved AssetBundleLoadingTools dependency");
        }

        [Test]
        public void ProgressReportsAreSurfacedDuringFirstDownload()
        {
            object config = NewConfig();
            GitHubHandler handler = new();
            MapReleaseFeed(handler, AddRelease(handler, "1.0.0", Payload));
            object service = CreateService(config, _ => { }, handler, TempDir());
            CollectingProgress progress = new();
            Task<bool> download = (Task<bool>)Service.GetMethod("DownloadAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(service, new object?[] { progress, CancellationToken.None })!;
            download.Wait();
            Assert.IsTrue(download.Result);
            for (int attempts = 0; attempts < 40 && !progress.Values.Contains(100); attempts++)
                Thread.Sleep(50);
            CollectionAssert.Contains(progress.Values, 100);
            Assert.IsTrue(progress.Values.All(value => value >= 0 && value <= 100));
        }

        [Test]
        public void FirstTimeCancellationLeavesMissingAndCleansPartial()
        {
            object config = NewConfig();
            GitHubHandler handler = new();
            string dir = TempDir();
            string entry = AddRelease(handler, "1.0.0", Payload);
            BlockingBody body = handler.MapBlockingBytes(BundleUrl("1.0.0", Payload), Payload);
            MapReleaseFeed(handler, entry);
            object service = CreateService(config, _ => { }, handler, dir);
            Task<bool> download = Download(service);
            Assert.IsTrue(body.ReadBlocked.Task.Wait(TimeSpan.FromSeconds(5)));
            CancelDownload(service);
            download.Wait();
            Assert.IsFalse(download.Result);
            Assert.AreEqual("Missing", StateName(service));
            Assert.AreEqual("High", QualityProp.GetValue(config)!.ToString(), "canceling the optional download must not disable procedural menu light reflections");
            CollectionAssert.IsEmpty(Directory.GetFiles(dir, "*.part-*"));
            Assert.IsTrue(NeedsDownload(service));
        }

        [Test]
        public void CorruptInstalledPackIsMissingAndStillMakesNoStartupHttp()
        {
            object config = NewConfig();
            GitHubHandler handler = new();
            string dir = TempDir();
            string path = WriteInstalled(dir, "1.0.0", Payload, isLocalBuild: false);
            File.WriteAllBytes(path, new byte[] { 9, 9, 9, 9 });
            object service = CreateService(config, _ => { }, handler, dir);
            Initialize(service);
            Assert.AreEqual("Missing", StateName(service));
            Assert.IsTrue(NeedsDownload(service));
            Assert.AreEqual(0, handler.CallCount(), "an invalid install must not start a background update check");
        }

        [Test]
        public void CloseWithInstalledPackDoesNotDeclineOrDisableReflections()
        {
            object config = NewConfig();
            QualityProp.SetValue(config, Enum.Parse(QualityEnum, "High"));
            GitHubHandler handler = new();
            string dir = TempDir();
            WriteInstalled(dir, "1.0.0", Payload, isLocalBuild: false);
            MapReleaseFeed(handler, AddRelease(handler, "1.1.0", UpdatedPayload));
            object service = CreateService(config, _ => { }, handler, dir);
            Initialize(service);
            Assert.NotNull(CheckForUpdate(service));
            InvokeClose(service);
            Assert.AreEqual("Ready", StateName(service));
            Assert.IsTrue(HasUpdate(service));
            Assert.AreEqual("High", QualityProp.GetValue(config)!.ToString());
            Assert.IsFalse((bool)DeclinedProp.GetValue(config)!);
            Assert.AreEqual(string.Empty, DeclinedUpdateProp.GetValue(config));
        }

        [Test]
        public void CloseWithMissingPackMarksInitialDownloadDeclined()
        {
            object config = NewConfig();
            object service = CreateService(config, _ => { }, new GitHubHandler(), TempDir());
            Initialize(service);
            InvokeClose(service);
            Assert.IsTrue((bool)DeclinedProp.GetValue(config)!);
            Assert.AreEqual("High", QualityProp.GetValue(config)!.ToString(), "closing the optional-pack prompt must not disable procedural menu light reflections");
        }

        [Test]
        public void DeclinedStartupWithoutPackPreservesConfiguredQuality()
        {
            object config = NewConfig();
            QualityProp.SetValue(config, Enum.Parse(QualityEnum, "High"));
            DeclinedProp.SetValue(config, true);
            object service = CreateService(config, _ => { }, new GitHubHandler(), TempDir());
            Initialize(service);
            Assert.AreEqual("Missing", StateName(service));
            Assert.AreEqual("High", QualityProp.GetValue(config)!.ToString(), "a persisted optional-pack decline must not disable procedural menu light reflections");
        }

        [Test]
        public void InitialDownloadFailurePreservesConfiguredQuality()
        {
            object config = NewConfig();
            QualityProp.SetValue(config, Enum.Parse(QualityEnum, "High"));
            GitHubHandler handler = new();
            string entry = AddRelease(handler, "1.0.0", Payload);
            handler.MapStatus(BundleUrl("1.0.0", Payload), HttpStatusCode.NotFound);
            MapReleaseFeed(handler, entry);
            object service = CreateService(config, _ => { }, handler, TempDir());
            Task<bool> download = Download(service);
            download.Wait();
            Assert.IsFalse(download.Result);
            Assert.AreEqual("Failed", StateName(service));
            Assert.AreEqual("High", QualityProp.GetValue(config)!.ToString(), "a failed optional-pack download must not disable procedural menu light reflections");
        }

        [TestCase("FerrofluidCubeEnabled")]
        [TestCase("FerrofluidSphereEnabled")]
        [TestCase("FluidCubeEnabled")]
        [TestCase("FluidSphereEnabled")]
        public void FirstFidgetToyEnabledThroughSettingsUiRepromptsAfterDecline(string propertyName)
        {
            object config = NewConfig();
            object service = CreateService(config, _ => { }, new GitHubHandler(), TempDir());
            Initialize(service);
            HookPrompts(service);
            Decline(service);
            Assert.AreEqual(0, PromptCount(service));
            RunSettingsUiTest(config, service, ui =>
            {
                SetSettingsProperty(ui, propertyName, true);
                Assert.AreEqual(1, PromptCount(service), $"{propertyName} must re-open the optional-pack prompt when it is the first enabled fidget toy");
                Assert.IsTrue((bool)ConfigType.GetProperty(propertyName)!.GetValue(config)!);
            });
        }

        [Test]
        public void FirstFidgetToyTransitionRulesThroughSettingsUi()
        {
            object config = NewConfig();
            object service = CreateService(config, _ => { }, new GitHubHandler(), TempDir());
            Initialize(service);
            HookPrompts(service);
            Decline(service);
            RunSettingsUiTest(config, service, ui =>
            {
                SetSettingsProperty(ui, "FerrofluidCubeEnabled", true);
                Assert.AreEqual(1, PromptCount(service));
                SetSettingsProperty(ui, "FerrofluidSphereEnabled", true);
                Assert.AreEqual(1, PromptCount(service), "a second fidget toy must not prompt while one is already enabled");
                SetSettingsProperty(ui, "FerrofluidCubeEnabled", false);
                SetSettingsProperty(ui, "FerrofluidSphereEnabled", false);
                Assert.AreEqual(1, PromptCount(service), "turning fidget toys off must not prompt");
                SetSettingsProperty(ui, "FluidCubeEnabled", true);
                Assert.AreEqual(2, PromptCount(service), "turning one back on after all were off must prompt again");
            });
        }

        [Test]
        public void BorderToggleDoesNotTriggerFirstFidgetToyPromptThroughSettingsUi()
        {
            object config = NewConfig();
            object service = CreateService(config, _ => { }, new GitHubHandler(), TempDir());
            Initialize(service);
            HookPrompts(service);
            Decline(service);
            RunSettingsUiTest(config, service, ui =>
            {
                SetSettingsProperty(ui, "FerrofluidBorderEnabled", false);
                SetSettingsProperty(ui, "FerrofluidBorderEnabled", true);
                Assert.AreEqual(0, PromptCount(service), "the SongCore border indicator is not a menu fidget toy");
            });
        }

        [Test]
        public void ReadyInstalledPackSuppressesFirstFidgetToyPromptThroughSettingsUi()
        {
            object config = NewConfig();
            string dir = TempDir();
            WriteInstalled(dir, "1.0.0", Payload, isLocalBuild: false);
            object service = CreateService(config, _ => { }, new GitHubHandler(), dir);
            Initialize(service);
            Assert.AreEqual("Ready", StateName(service));
            HookPrompts(service);
            RunSettingsUiTest(config, service, ui =>
            {
                SetSettingsProperty(ui, "FerrofluidCubeEnabled", true);
                Assert.AreEqual(0, PromptCount(service));
            });
        }

        [Test]
        public void CheckingFirstFidgetToyPromptsOnceWhenInitializeFindsMissingPack()
        {
            object config = NewConfig();
            object service = CreateService(config, _ => { }, new GitHubHandler(), TempDir());
            HookPrompts(service);
            RunSettingsUiTest(config, service, ui =>
            {
                SetSettingsProperty(ui, "FerrofluidCubeEnabled", true);
                WaitFor(() => PromptCount(service) == 1, "checking initialization did not produce the missing-pack prompt");
                Assert.AreEqual("Missing", StateName(service));
                Thread.Sleep(100);
                Assert.AreEqual(1, PromptCount(service), "checking initialization must own exactly one prompt");
            });
        }

        [Test]
        public void CheckingFirstFidgetToyDoesNotPromptWhenInitializeFindsReadyPack()
        {
            object config = NewConfig();
            string dir = TempDir();
            WriteInstalled(dir, "1.0.0", Payload, isLocalBuild: false);
            object service = CreateService(config, _ => { }, new GitHubHandler(), dir);
            HookPrompts(service);
            RunSettingsUiTest(config, service, ui =>
            {
                SetSettingsProperty(ui, "FerrofluidCubeEnabled", true);
                WaitFor(() => StateName(service) == "Ready", "checking initialization did not resolve the installed pack");
                Thread.Sleep(100);
                Assert.AreEqual(0, PromptCount(service));
            });
        }

        [Test]
        public void FailedDownloadStillAllowsFirstFidgetToyRepromptThroughSettingsUi()
        {
            object config = NewConfig();
            GitHubHandler handler = new();
            string entry = AddRelease(handler, "1.0.0", Payload);
            handler.MapStatus(BundleUrl("1.0.0", Payload), HttpStatusCode.NotFound);
            MapReleaseFeed(handler, entry);
            object service = CreateService(config, _ => { }, handler, TempDir());
            Task<bool> download = Download(service);
            download.Wait();
            Assert.IsFalse(download.Result);
            Assert.AreEqual("Failed", StateName(service));
            HookPrompts(service);
            RunSettingsUiTest(config, service, ui =>
            {
                SetSettingsProperty(ui, "FluidSphereEnabled", true);
                Assert.AreEqual(1, PromptCount(service));
            });
        }

        [Test]
        public void FirstFidgetToyPromptRespectsNoneUnavailableAndDownloadingStates()
        {
            object noneConfig = NewConfig();
            object noneService = CreateService(noneConfig, _ => { }, new GitHubHandler(), TempDir());
            Initialize(noneService);
            HookPrompts(noneService);
            RunSettingsUiTest(noneConfig, noneService, ui =>
            {
                SetSettingsProperty(ui, "FerrofluidCubeEnabled", true);
                Assert.AreEqual(1, PromptCount(noneService), "the High-quality control case must prompt");
            });

            object qualityConfig = NewConfig();
            QualityProp.SetValue(qualityConfig, Enum.Parse(QualityEnum, "None"));
            object qualityService = CreateService(qualityConfig, _ => { }, new GitHubHandler(), TempDir());
            Initialize(qualityService);
            HookPrompts(qualityService);
            RunSettingsUiTest(qualityConfig, qualityService, ui =>
            {
                SetSettingsProperty(ui, "FerrofluidCubeEnabled", true);
                Assert.AreEqual(0, PromptCount(qualityService), "quality None suppresses the optional captured-room prompt");
            });

            foreach (string stateName in new[] { "Unavailable", "Downloading" })
            {
                object config = NewConfig();
                object service = CreateService(config, _ => { }, new GitHubHandler(), TempDir());
                Initialize(service);
                StateProp.SetValue(service, Enum.Parse(State, stateName));
                HookPrompts(service);
                RunSettingsUiTest(config, service, ui =>
                {
                    SetSettingsProperty(ui, "FerrofluidCubeEnabled", true);
                    Assert.AreEqual(0, PromptCount(service), $"{stateName} must not open another download prompt");
                });
            }
        }

        private static object NewConfig() => Activator.CreateInstance(ConfigType, true)!;

        private static object CreateSettingsUi(object config, object service)
        {
            Type settingsType = Plugin.GetType("ChromaGLS.Settings.ChromaGLSSettingsUI", true)!;
            Type packUiType = Plugin.GetType("ChromaGLS.Settings.FerrofluidReflectionDownloadUI", true)!;
            object settings = FormatterServices.GetUninitializedObject(settingsType);
            object packUi = FormatterServices.GetUninitializedObject(packUiType);
            packUiType.GetField("_service", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(packUi, service);
            settingsType.GetField("_config", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(settings, config);
            settingsType.GetField("_packUI", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(settings, packUi);
            return settings;
        }

        private static void RunSettingsUiTest(object config, object service, Action<object> body)
        {
            Type environmentType = Plugin.GetType("ChromaGLS.Settings.FerrofluidEnvironmentObjects", true)!;
            string[] names =
            {
                "_config",
                "_manager",
                "_cubeEnabled",
                "_sphereEnabled",
                "_fluidCubeEnabled",
                "_fluidSphereEnabled",
                "_menuActive",
            };
            FieldInfo[] fields = names.Select(name => environmentType.GetField(name, BindingFlags.Static | BindingFlags.NonPublic)!).ToArray();
            object?[] previous = fields.Select(field => field.GetValue(null)).ToArray();
            Type effectType = Plugin.GetType("ChromaGLS.Settings.ChromaGlsRequirementEffect", true)!;
            FieldInfo ferrofluidEnabled = effectType.GetField("_ferrofluidEnabled", BindingFlags.Static | BindingFlags.NonPublic)!;
            object? previousFerrofluidEnabled = ferrofluidEnabled.GetValue(null);
            try
            {
                foreach (FieldInfo field in fields)
                {
                    if (field.Name == "_config")
                        field.SetValue(null, config);
                    else
                        field.SetValue(null, field.FieldType == typeof(bool) ? false : null);
                }

                body(CreateSettingsUi(config, service));
            }
            finally
            {
                for (int index = 0; index < fields.Length; index++)
                    fields[index].SetValue(null, previous[index]);
                ferrofluidEnabled.SetValue(null, previousFerrofluidEnabled);
            }
        }

        private static void SetSettingsProperty(object settings, string propertyName, bool value) =>
            settings.GetType().GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!.SetValue(settings, value);

        private static void WaitFor(Func<bool> condition, string message)
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(5);
            while (!condition())
            {
                if (DateTime.UtcNow > deadline)
                    Assert.Fail(message);
                Thread.Sleep(10);
            }
        }

        private static object CreateService(object config, Action<string?> callback, HttpMessageHandler handler, string dir)
        {
            ConstructorInfo? ctor = Service.GetConstructor(
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
                null,
                new[] { ConfigType, typeof(Action<string?>), typeof(HttpMessageHandler), typeof(string) },
                null);
            object service = (ctor ?? throw new MissingMethodException("Service test ctor not found.")).Invoke(new object?[] { config, callback, handler, dir });
            if (service is IDisposable disposable)
                Services.Add(disposable);
            return service;
        }

        private static string TempDir()
        {
            string dir = Path.Combine(TestContext.CurrentContext.WorkDirectory, "p-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(dir);
            Dirs.Add(dir);
            return dir;
        }

        private static string Hash(byte[] bytes)
        {
            using SHA256 sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", string.Empty).ToLowerInvariant();
        }

        private static string AssetName(byte[] bytes) => "ChromaGLS-Ferrofluid-Reflections-" + Hash(bytes) + ".bundle";

        private static string BundleUrl(string version, byte[] bytes) => $"https://example.invalid/{version}/{AssetName(bytes)}";

        private static string DescriptorUrl(string version, byte[] bytes) => $"https://example.invalid/{version}/ferrofluid-reflections-pack-{Hash(bytes)}.json";

        private static string ManifestJson(
            string version,
            byte[] bytes,
            string downloadUrl,
            bool? isLocalBuild = null,
            string schemaVersionJson = CurrentSchemaVersionJson)
        {
            string localBuild = isLocalBuild.HasValue ? $",\"localBuild\":{(isLocalBuild.Value ? "true" : "false")}" : string.Empty;
            return $"{{\"schemaVersion\":{schemaVersionJson},\"version\":\"{version}\",\"assetName\":\"{AssetName(bytes)}\",\"sha256\":\"{Hash(bytes)}\",\"byteLength\":{bytes.Length},\"downloadUrl\":\"{downloadUrl}\"{localBuild}}}";
        }

        private static string WriteInstalled(string dir, string version, byte[] bytes, bool isLocalBuild)
        {
            string path = Path.Combine(dir, AssetName(bytes));
            File.WriteAllBytes(path, bytes);
            string url = isLocalBuild ? string.Empty : "https://example.invalid/installed/" + AssetName(bytes);
            File.WriteAllText(Path.Combine(dir, "installed-reflection-pack.json"), ManifestJson(version, bytes, url, isLocalBuild));
            return path;
        }

        private static string EmptyReleaseEntry(string tag) =>
            $"{{\"tag_name\":\"{tag}\",\"draft\":false,\"prerelease\":false,\"assets\":[]}}";

        private static string AddRelease(
            GitHubHandler handler,
            string version,
            byte[] bytes,
            byte[]? servedBytes = null,
            string schemaVersionJson = CurrentSchemaVersionJson,
            string? manifestVersion = null,
            bool includeBundleAsset = true,
            bool draft = false,
            bool prerelease = false,
            string? tag = null)
        {
            string descriptorUrl = DescriptorUrl(version, bytes);
            string bundleUrl = BundleUrl(version, bytes);
            string descriptor = ManifestJson(manifestVersion ?? version, bytes, bundleUrl, schemaVersionJson: schemaVersionJson);
            handler.MapJson(descriptorUrl, descriptor);
            handler.MapBytes(bundleUrl, servedBytes ?? bytes);
            string descriptorAsset = $"{{\"name\":\"ferrofluid-reflections-pack.json\",\"browser_download_url\":\"{descriptorUrl}\"}}";
            string bundleAsset = includeBundleAsset
                ? $",{{\"name\":\"{AssetName(bytes)}\",\"browser_download_url\":\"{bundleUrl}\",\"size\":{bytes.Length}}}"
                : string.Empty;
            return $"{{\"tag_name\":\"{tag ?? "reflections-v" + version}\",\"draft\":{(draft ? "true" : "false")},\"prerelease\":{(prerelease ? "true" : "false")},\"assets\":[{descriptorAsset}{bundleAsset}]}}";
        }

        private static void MapReleaseFeed(GitHubHandler handler, params string[] entries)
        {
            handler.MapJson(ReleasesUrl(), "[" + string.Join(",", entries) + "]");
        }

        private static string ReleasesUrl() =>
            (string)ResolverType.GetField("ReleasesApiUrl", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(null)!;

        private static object? ParseManifest(string json, bool requireDownloadUrl = false)
        {
            MethodInfo tryParse = ManifestType.GetMethod("TryParse", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!;
            object?[] args = { json, null, requireDownloadUrl };
            bool success = (bool)tryParse.Invoke(null, args)!;
            return success ? args[1] : null;
        }

        private static object? FetchManifest(GitHubHandler handler)
        {
            MethodInfo fetch = ResolverType.GetMethod("FetchLatestCompatibleAsync", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!;
            using HttpClient client = new(handler);
            object taskObject = fetch.Invoke(null, new object[] { client, CancellationToken.None })!;
            ((Task)taskObject).Wait();
            return taskObject.GetType().GetProperty("Result")!.GetValue(taskObject);
        }

        private static object? ManifestValue(object? manifest, string property)
        {
            if (manifest == null)
                return null;
            return ManifestType.GetProperty(property, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(manifest);
        }

        private static object? InstalledManifest(object service) => Property(service, "InstalledManifest");

        private static object? Property(object instance, string name) =>
            Service.GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(instance);

        private static string StateName(object service) => Enum.GetName(State, StateProp.GetValue(service)!)!;

        private static bool HasUpdate(object service) => (bool)Property(service, "HasUpdateAvailable")!;

        private static bool NeedsDownload(object service) => (bool)Property(service, "NeedsDownload")!;

        private static void Initialize(object service) =>
            ((Task)Service.GetMethod("InitializeAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(service, null)!).Wait();

        private static object? CheckForUpdate(object service)
        {
            object taskObject = Service.GetMethod("CheckForUpdateAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(service, null)!;
            ((Task)taskObject).Wait();
            return taskObject.GetType().GetProperty("Result")!.GetValue(taskObject);
        }

        private static Task<bool> Download(object service, CancellationToken cancel = default) =>
            (Task<bool>)Service.GetMethod("DownloadAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(service, new object?[] { null, cancel })!;

        private static void CancelDownload(object service) =>
            Service.GetMethod("CancelDownload", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(service, null);

        private static void Decline(object service) =>
            Service.GetMethod("Decline", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(service, null);

        private static bool Offer(object service) =>
            (bool)Service.GetMethod("TryOfferDownload", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(service, null)!;

        private static void NotifyRequest(object service) =>
            Service.GetMethod("NotifyReflectionsRequested", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(service, null);

        private static void RequestQuality(object service, string quality)
        {
            object parsed = Enum.Parse(QualityEnum, quality);
            Service.GetMethod("RequestQuality", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(service, new[] { parsed });
        }

        private static void HookPrompts(object service)
        {
            int count = 0;
            EventInfo prompt = Service.GetEvent("DownloadPromptRequested", BindingFlags.Instance | BindingFlags.NonPublic)!;
            prompt.GetAddMethod(true)!.Invoke(service, new object[] { (Action)(() => count++) });
            PromptCounters.Add(service, () => count);
        }

        private static int PromptCount(object service) =>
            PromptCounters.TryGetValue(service, out Func<int>? count) ? count() : 0;

        private static void InvokeClose(object service)
        {
            Type ui = Plugin.GetType("ChromaGLS.Settings.FerrofluidReflectionDownloadUI", true)!;
            object instance = FormatterServices.GetUninitializedObject(ui);
            ui.GetField("_service", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(instance, service);
            ui.GetMethod("CloseClicked", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(instance, null);
        }

        private sealed class QueuedSynchronizationContext : SynchronizationContext
        {
            private readonly object _sync = new();
            private readonly Queue<KeyValuePair<SendOrPostCallback, object?>> _callbacks = new();

            public override void Post(SendOrPostCallback callback, object? state)
            {
                lock (_sync)
                    _callbacks.Enqueue(new KeyValuePair<SendOrPostCallback, object?>(callback, state));
            }

            internal void PumpUntilCompleted(Task task)
            {
                DateTime deadline = DateTime.UtcNow.AddSeconds(10);
                while (!task.IsCompleted)
                {
                    if (!TryRunOne())
                        Thread.Sleep(1);
                    if (DateTime.UtcNow > deadline)
                        throw new TimeoutException("The synchronized asynchronous operation did not complete.");
                }

                while (TryRunOne())
                {
                }

                task.GetAwaiter().GetResult();
            }

            private bool TryRunOne()
            {
                KeyValuePair<SendOrPostCallback, object?> callback;
                lock (_sync)
                {
                    if (_callbacks.Count == 0)
                        return false;
                    callback = _callbacks.Dequeue();
                }

                callback.Key(callback.Value);
                return true;
            }
        }

        private sealed class CollectingProgress : IProgress<int>
        {
            private readonly object _sync = new();
            private readonly List<int> _values = new();

            internal IReadOnlyList<int> Values
            {
                get
                {
                    lock (_sync)
                        return _values.ToArray();
                }
            }

            public void Report(int value)
            {
                lock (_sync)
                    _values.Add(value);
            }
        }

        private sealed class GitHubHandler : HttpMessageHandler
        {
            private readonly object _sync = new();
            private readonly Dictionary<string, Func<HttpResponseMessage>> _responses = new();
            private readonly List<string> _requests = new();

            internal int CallCount()
            {
                lock (_sync)
                    return _requests.Count;
            }

            internal int CountUrl(string url)
            {
                lock (_sync)
                    return _requests.Count(request => request == url);
            }

            internal void MapJson(string url, string json)
            {
                byte[] bytes = Encoding.UTF8.GetBytes(json);
                Map(url, () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) });
            }

            internal void MapBytes(string url, byte[] bytes, long? announcedLength = null)
            {
                Map(
                    url,
                    () =>
                    {
                        ByteArrayContent content = new(bytes);
                        if (announcedLength.HasValue)
                            content.Headers.ContentLength = announcedLength.Value;
                        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
                    });
            }

            internal BlockingBody MapBlockingBytes(string url, byte[] bytes)
            {
                BlockingBody body = new(bytes);
                Map(url, () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(body) });
                return body;
            }

            internal void MapStatus(string url, HttpStatusCode status) =>
                Map(url, () => new HttpResponseMessage(status) { Content = new StringContent(string.Empty) });

            internal bool RespondOnThreadPool { get; set; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                string url = request.RequestUri!.ToString();
                Func<HttpResponseMessage>? response;
                lock (_sync)
                {
                    _requests.Add(url);
                    _responses.TryGetValue(url, out response);
                }

                if (RespondOnThreadPool)
                    return Task.Run(() => CreateResponse(response));
                return Task.FromResult(CreateResponse(response));
            }

            private static HttpResponseMessage CreateResponse(Func<HttpResponseMessage>? response) =>
                response != null
                    ? response()
                    : new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent(string.Empty) };

            private void Map(string url, Func<HttpResponseMessage> response)
            {
                lock (_sync)
                    _responses[url] = response;
            }
        }

        private sealed class BlockingBody : Stream
        {
            private readonly MemoryStream _data;
            private readonly TaskCompletionSource<bool> _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
            private int _reads;

            internal BlockingBody(byte[] bytes)
            {
                _data = new MemoryStream(bytes);
            }

            internal TaskCompletionSource<bool> ReadBlocked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }

            internal void Release() => _release.TrySetResult(true);

            public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            {
                if (_reads++ > 0)
                {
                    ReadBlocked.TrySetResult(true);
                    using (cancellationToken.Register(() => _release.TrySetCanceled()))
                        await _release.Task.ConfigureAwait(false);
                }

                return _data.Read(buffer, offset, Math.Min(count, 2));
            }

            public override int Read(byte[] buffer, int offset, int count) => _data.Read(buffer, offset, count);
            public override void Flush() => throw new NotSupportedException();
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    _release.TrySetCanceled();
                    _data.Dispose();
                }

                base.Dispose(disposing);
            }
        }
    }
}

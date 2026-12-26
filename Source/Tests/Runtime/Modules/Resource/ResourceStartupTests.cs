using System;
using System.Collections;
using System.IO;
using System.Threading;
using Blanketmen.Hypnos.Resource;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests.Resource
{
    [Category("Behavior")]
    public class ResourceStartupTests
    {
        private sealed class RecordingSource : IContentSource
        {
            public int Calls { get; private set; }

            public UniTask<ContentSourceResult> FetchAsync(string fileName, long offset, IContentReceiver receiver,
                CancellationToken cancellationToken)
            {
                Calls++;
                return UniTask.FromResult(ContentSourceResult.FileNotFound);
            }
        }

        private static ContentManifest CreateManifest(byte value)
        {
            string hash = ContentHash.Compute(new[] { value });
            ContentFile file = new ContentFile(hash, 1, ContentFileKind.RawFile);
            return new ContentManifest(new[] { file }, new[] { new ManifestEntry("Data/file.bin", ContentKind.RawFile, hash) });
        }

        private string directory;
        private string installerDirectory;
        private RecordingSource source;

        [SetUp]
        public void SetUp()
        {
            directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;
            installerDirectory = Directory.CreateDirectory(Path.Combine(directory, "installer")).FullName;
            source = new RecordingSource();
        }

        [TearDown]
        public void TearDown()
        {
            Directory.Delete(directory, true);
        }

        private void Install(ContentManifest manifest)
        {
            File.WriteAllBytes(Path.Combine(installerDirectory, InstallerLayout.ManifestName), manifest.Write());
            File.WriteAllBytes(Path.Combine(installerDirectory, InstallerLayout.FileListName), Array.Empty<byte>());
        }

        private ContentStorage OpenStorage() => new ContentStorage(directory, new FileInstallerContent(installerDirectory));

        private async UniTask CheckStartupAsync(string expected)
        {
            ResourceManager manager = new ResourceManager(new ResourceConfig(directory, source), OpenStorage());
            ResourceResult result = await manager.StartAsync();
            Assert.IsTrue(result.IsSuccess);
            Assert.AreEqual(expected, manager.CurrentVersionId);
            Assert.AreEqual(0, source.Calls);
        }

        [UnityTest, Timeout(10000)]
        public IEnumerator StartupUsesTheInstallerWithoutAnActivationRecord() => UniTask.ToCoroutine(async () =>
        {
            ContentManifest builtIn = CreateManifest(1);
            Install(builtIn);
            await CheckStartupAsync(builtIn.VersionId);
        });

        private async UniTask SetActivationAsync(ContentManifest active)
        {
            ContentStorage storage = OpenStorage();
            await storage.ReadInstallerAsync();
            Assert.AreEqual(ResourceFailureReason.None, storage.SaveManifest(active.VersionId, active.Write()));
            Assert.AreEqual(ResourceFailureReason.None, storage.WriteActivation(active.VersionId));
        }

        [UnityTest, Timeout(10000)]
        public IEnumerator StartupUsesTheLastActivationWithTheSameInstaller() => UniTask.ToCoroutine(async () =>
        {
            Install(CreateManifest(1));
            ContentManifest active = CreateManifest(2);
            await SetActivationAsync(active);
            await CheckStartupAsync(active.VersionId);
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator StartupCanRestoreAnActivationWhenNeitherInstallationHasBuiltInContent() => UniTask.ToCoroutine(async () =>
        {
            ContentManifest active = CreateManifest(2);
            await SetActivationAsync(active);
            await CheckStartupAsync(active.VersionId);
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator StartupWithoutAnyLocalVersionSucceedsWithoutASource() => UniTask.ToCoroutine(async () =>
        {
            ResourceManager manager = new ResourceManager(new ResourceConfig(directory), OpenStorage());
            Assert.IsTrue((await manager.StartAsync()).IsSuccess);
            Assert.IsNull(manager.CurrentVersionId);
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator ChangedInstallerSelectsTheNewBuiltInVersionAndPreservesDownloadedFiles() => UniTask.ToCoroutine(async () =>
        {
            Install(CreateManifest(1));
            ContentManifest active = CreateManifest(2);
            await SetActivationAsync(active);
            ContentStorage storage = OpenStorage();
            string hash = active.Entries["Data/file.bin"].FileHash;
            using (Stream stream = storage.OpenPartial(hash, 0))
            {
                stream.WriteByte(2);
            }
            Assert.AreEqual(ResourceFailureReason.None, storage.CommitPartial(active.Files[hash]));
            ContentManifest updated = CreateManifest(3);
            Install(updated);
            await CheckStartupAsync(updated.VersionId);
            CollectionAssert.AreEqual(new byte[] { 2 }, File.ReadAllBytes(storage.GetLocation(hash)));
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator DamagedRecordFallsBackToTheBuiltInVersion() => UniTask.ToCoroutine(async () =>
        {
            ContentManifest builtIn = CreateManifest(1);
            Install(builtIn);
            await SetActivationAsync(CreateManifest(2));
            File.AppendAllText(Path.Combine(directory, "Hypnos.Resource", "activation"), "damage");
            await CheckStartupAsync(builtIn.VersionId);
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator ValidButSubstitutedManifestCannotRestoreTheRecordedVersion() => UniTask.ToCoroutine(async () =>
        {
            ContentManifest builtIn = CreateManifest(1);
            Install(builtIn);
            ContentManifest active = CreateManifest(2);
            await SetActivationAsync(active);
            File.WriteAllBytes(Path.Combine(directory, "Hypnos.Resource", "manifests", active.VersionId), CreateManifest(3).Write());
            await CheckStartupAsync(builtIn.VersionId);
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator TruncatedManifestWithoutAnInstallerLeavesNoCurrentVersion() => UniTask.ToCoroutine(async () =>
        {
            ContentManifest active = CreateManifest(2);
            await SetActivationAsync(active);
            File.WriteAllBytes(Path.Combine(directory, "Hypnos.Resource", "manifests", active.VersionId), new byte[] { 1 });
            await CheckStartupAsync(null);
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator LoadsWaitForStartupBeforeReportingNoCurrentVersion() => UniTask.ToCoroutine(async () =>
        {
            ResourceManager manager = new ResourceManager(new ResourceConfig(directory, source), OpenStorage());
            UniTask<ResourceResult<IRawFileHandle>> raw = manager.LoadRawFileAsync("Data/a.bin");
            UniTask<ResourceResult<ISceneHandle>> scene = manager.LoadSceneAsync("Scenes/main.unity");
            UniTask<ResourceResult<IAssetHandle<UnityEngine.GameObject>>> asset = manager.LoadAssetAsync<UnityEngine.GameObject>("UI/a.prefab");
            Assert.AreEqual(UniTaskStatus.Pending, raw.Status);
            Assert.AreEqual(UniTaskStatus.Pending, scene.Status);
            Assert.AreEqual(UniTaskStatus.Pending, asset.Status);
            Assert.IsTrue((await manager.StartAsync()).IsSuccess);
            Assert.AreEqual(ResourceFailureReason.NoCurrentVersion, (await raw).Failure);
            Assert.AreEqual(ResourceFailureReason.NoCurrentVersion, (await scene).Failure);
            Assert.AreEqual(ResourceFailureReason.NoCurrentVersion, (await asset).Failure);
            Assert.AreEqual(0, source.Calls);
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator UnsupportedInstallerVersionIsReportedWithoutSelectingIt() => UniTask.ToCoroutine(async () =>
        {
            File.WriteAllBytes(Path.Combine(installerDirectory, InstallerLayout.ManifestName),
                BitConverter.GetBytes(ContentManifest.FormatVersion + 1));
            ResourceManager manager = new ResourceManager(new ResourceConfig(directory, source), OpenStorage());
            Assert.AreEqual(ResourceFailureReason.UnsupportedManifestFormat, (await manager.StartAsync()).Failure);
            Assert.IsNull(manager.CurrentVersionId);
            Assert.AreEqual(0, source.Calls);
        });
    }
}

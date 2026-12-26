using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Threading;
using Blanketmen.Hypnos.Resource;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests.Resource
{
    [Category("Behavior")]
    public class ManifestRetrievalTest : UpdateTestBase
    {
        [UnityTest, Timeout(10000)]
        public IEnumerator ManifestPublicationCanBeRetriedAfterFreeingSpaceWithoutChangingTheActiveVersion() => UniTask.ToCoroutine(async () =>
        {
            string original = Save(RawManifest(1));
            storage.WriteActivation(original);
            ContentManifest target = RawManifest(2);
            ControlledFiles files = new ControlledFiles { beforeReplace = () => throw new IOException("Disk full", 112) };
            ContentStorage local = OpenStorage(files);
            ResourceModule module = new ResourceModule(new ResourceOptions(directory, source, retryCount: 2), local);
            source.respond = (name, offset, receiver, token) => UniTask.FromResult(Send(receiver, target.Write()));
            try
            {
                await module.StartAsync();
                Assert.AreEqual(ResourceFailure.InsufficientSpace, (await module.FetchManifestAsync(target.VersionId)).Failure);
                Assert.AreEqual(original, module.CurrentVersionId);
                Assert.AreEqual(ResourceFailure.ManifestNotFound, module.GetRequiredBytes(target.VersionId, SingleFile).Failure);
                Assert.AreEqual(1, source.calls.Count);

                files.beforeReplace = null;
                Assert.IsTrue((await module.FetchManifestAsync(target.VersionId)).IsSuccess);
                Assert.AreEqual(1, module.GetRequiredBytes(target.VersionId, SingleFile).Value);
                Assert.AreEqual(original, module.CurrentVersionId);
            }
            finally
            {
                await module.EndAsync();
            }
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator ConcurrentRequestsShareOneVerifiedManifestAndReuseItWithoutActivation() => UniTask.ToCoroutine(async () =>
        {
            ContentManifest manifest = new ContentManifest(Array.Empty<ContentFile>(), Array.Empty<ManifestEntry>());
            string version = manifest.VersionId;
            UniTaskCompletionSource release = new UniTaskCompletionSource();
            source.respond = async (name, offset, receiver, token) =>
            {
                await release.Task;
                return Send(receiver, manifest.Write());
            };
            ResourceModule module = new ResourceModule(new ResourceOptions(directory, source), storage);
            await module.StartAsync();
            UniTask<ResourceResult> first = module.FetchManifestAsync(version);
            UniTask<ResourceResult> second = module.FetchManifestAsync(version);
            release.TrySetResult();
            Assert.IsTrue((await first).IsSuccess);
            Assert.IsTrue((await second).IsSuccess);
            Assert.IsTrue((await module.FetchManifestAsync(version)).IsSuccess);
            CollectionAssert.AreEqual(new[] { (version, 0L) }, source.calls);
            Assert.AreEqual(version, storage.ReadManifest(version).Value.VersionId);
            Assert.IsNull(module.CurrentVersionId);
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator AManifestRetriesFromZeroAndRejectsCorruptionAndNewerFormats() => UniTask.ToCoroutine(async () =>
        {
            byte[] future = BitConverter.GetBytes(ContentManifest.FormatVersion + 1);
            string version = ContentHash.Compute(future);
            source.respond = (name, offset, receiver, token) =>
                UniTask.FromResult(Send(receiver, source.calls.Count <= 2 ? new byte[] { 8 } : future));
            ResourceModule module = new ResourceModule(new ResourceOptions(directory, source, retryCount: 1), storage);
            await module.StartAsync();
            Assert.AreEqual(ResourceFailure.FileDamaged, (await module.FetchManifestAsync(version)).Failure);
            Assert.AreEqual(ResourceFailure.UnsupportedManifestFormat, (await module.FetchManifestAsync(version)).Failure);
            CollectionAssert.AreEqual(new[] { (version, 0L), (version, 0L), (version, 0L) }, source.calls);
            Assert.AreEqual(ResourceFailure.ManifestNotFound, storage.ReadManifest(version).Failure);
            Assert.IsNull(module.CurrentVersionId);
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator VersionAndDownloadOperationsWaitForTheInstallerButCapacityRequiresStartup() => UniTask.ToCoroutine(async () =>
        {
            string installer = Directory.CreateDirectory(Path.Combine(directory, "installer")).FullName;
            ContentManifest manifest = RawManifest(1);
            string version = manifest.VersionId;
            string hash = manifest.Files.Keys.Single();
            File.WriteAllBytes(Path.Combine(installer, InstallerLayout.ManifestName), manifest.Write());
            File.WriteAllBytes(Path.Combine(installer, InstallerLayout.FileListName), InstallerLayout.WriteFileList(new[] { hash }));
            File.WriteAllBytes(Path.Combine(installer, InstallerLayout.FileName(hash)), new byte[] { 1 });
            ResourceModule module = new ResourceModule(new ResourceOptions(directory), storage);
            UniTask<ResourceResult> fetch = module.FetchManifestAsync(version);
            UniTask<ActivationResult> activation = module.ActivateAsync(version);
            UniTask<ResourceResult> download = module.DownloadAsync(version, SingleFile);
            Assert.AreEqual(UniTaskStatus.Pending, fetch.Status);
            Assert.AreEqual(UniTaskStatus.Pending, activation.Status);
            Assert.AreEqual(UniTaskStatus.Pending, download.Status);
            Assert.Throws<InvalidOperationException>(() => module.GetRequiredBytes(version, SingleFile));
            Assert.IsTrue((await module.StartAsync()).IsSuccess);
            Assert.IsTrue((await fetch).IsSuccess);
            Assert.IsTrue((await activation).IsSuccess);
            Assert.IsTrue((await download).IsSuccess);
            Assert.AreEqual(0, module.GetRequiredBytes(version, SingleFile).Value);
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator LocalOperationsNeedNoSourceAndOnlyMissingBytesRequireOne() => UniTask.ToCoroutine(async () =>
        {
            string first = Save(RawManifest(1));
            string missing = RawManifest(2).VersionId;
            ResourceModule module = new ResourceModule(new ResourceOptions(directory), storage);
            await module.StartAsync();
            Assert.AreEqual(ResourceFailure.ManifestNotFound, module.GetRequiredBytes(missing, SingleFile).Failure);
            Assert.AreEqual(ResourceFailure.ManifestNotFound, (await module.DownloadAsync(missing, SingleFile)).Failure);
            Assert.AreEqual(ResourceFailure.ManifestNotFound, (await module.ActivateAsync(missing)).Failure);
            Assert.IsTrue((await module.FetchManifestAsync(first)).IsSuccess);
            Assert.IsTrue((await module.ActivateAsync(first)).IsSuccess);
            StringAssert.Contains(missing, (await CaptureAsync(module.FetchManifestAsync(missing))).Message);
            StringAssert.Contains(ContentHash.Compute(new byte[] { 1 }),
                (await CaptureAsync(module.DownloadAsync(first, SingleFile))).Message);
            Assert.AreEqual(first, module.CurrentVersionId);
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator CanceledManifestRetrievalDoesNotPublishAndANewAttemptStartsAtZero() => UniTask.ToCoroutine(async () =>
        {
            string original = Save(RawManifest(5));
            storage.WriteActivation(original);
            ContentManifest manifest = RawManifest(6);
            string target = manifest.VersionId;
            ResourceModule module = new ResourceModule(new ResourceOptions(directory, source, retryCount: 1), storage);
            await module.StartAsync();
            using CancellationTokenSource cancel = new CancellationTokenSource();
            source.respond = async (name, offset, receiver, token) =>
            {
                if (source.calls.Count == 1)
                {
                    Send(receiver, new byte[] { 1 });
                    await UniTask.WaitUntil(() => token.IsCancellationRequested);
                    token.ThrowIfCancellationRequested();
                }
                if (source.calls.Count == 2)
                {
                    Send(receiver, new byte[] { 1 });
                    return ContentSourceResult.TemporaryFailure;
                }
                return Send(receiver, manifest.Write());
            };
            UniTask<ResourceResult> task = module.FetchManifestAsync(target, cancel.Token);
            await UniTask.WaitUntil(() => source.calls.Count > 0);
            cancel.Cancel();
            Assert.AreEqual(ResourceFailure.Canceled, (await task).Failure);
            Assert.AreEqual(ResourceFailure.ManifestNotFound, storage.ReadManifest(target).Failure);
            Assert.IsTrue((await module.FetchManifestAsync(target)).IsSuccess);
            Assert.AreEqual(original, module.CurrentVersionId);
            CollectionAssert.AreEqual(new long[] { 0, 0, 0 }, source.calls.Select(call => call.offset));
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator DamagedSavedManifestIsMissingUntilFetchedAgain() => UniTask.ToCoroutine(async () =>
        {
            string original = Save(RawManifest(1));
            storage.WriteActivation(original);
            byte[] data = { 2, 3 };
            ContentManifest manifest = RawManifest(data);
            string target = Save(manifest);
            string path = Path.Combine(directory, "Hypnos.Resource", "manifests", target);
            File.WriteAllBytes(path, new byte[] { 1 });
            source.respond = (name, offset, receiver, token) =>
                UniTask.FromResult(Send(receiver, name == target ? manifest.Write() : data, offset));
            ResourceModule module = new ResourceModule(new ResourceOptions(directory, source), storage);
            try
            {
                Assert.IsTrue((await module.StartAsync()).IsSuccess);
                ResourceFailure[] failures =
                {
                    (await module.ActivateAsync(target)).Failure,
                    module.GetRequiredBytes(target, SingleFile).Failure,
                    (await module.DownloadAsync(target, SingleFile)).Failure
                };
                Assert.That(failures, Is.All.EqualTo(ResourceFailure.ManifestNotFound));
                Assert.IsEmpty(source.calls);
                Assert.AreEqual(original, module.CurrentVersionId);

                Assert.IsTrue((await module.FetchManifestAsync(target)).IsSuccess);
                CollectionAssert.AreEqual(manifest.Write(), File.ReadAllBytes(path));
                Assert.AreEqual(data.Length, module.GetRequiredBytes(target, SingleFile).Value);
                Assert.IsTrue((await module.DownloadAsync(target, SingleFile)).IsSuccess);
                Assert.IsTrue((await module.ActivateAsync(target)).IsSuccess);
                Assert.AreEqual(target, module.CurrentVersionId);
                CollectionAssert.AreEqual(new[] { (target, 0L), (ContentHash.Compute(data), 0L) }, source.calls);
            }
            finally
            {
                await module.EndAsync();
            }
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator UnsupportedLocalManifestDoesNotReplaceAnActiveVersion() => UniTask.ToCoroutine(async () =>
        {
            string original = Save(RawManifest(1));
            storage.WriteActivation(original);
            byte[] newer = BitConverter.GetBytes(ContentManifest.FormatVersion + 1);
            string version = ContentHash.Compute(newer);
            File.WriteAllBytes(Path.Combine(directory, "Hypnos.Resource", "manifests", version), newer);
            ResourceModule module = new ResourceModule(new ResourceOptions(directory, source), storage);
            await module.StartAsync();
            Assert.AreEqual(ResourceFailure.UnsupportedManifestFormat, (await module.ActivateAsync(version)).Failure);
            Assert.AreEqual(original, module.CurrentVersionId);
            Assert.AreEqual(original, storage.ReadActivation());
            Assert.IsEmpty(source.calls);
        });
    }
}

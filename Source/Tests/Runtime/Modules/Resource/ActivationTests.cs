using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Threading;
using Blanketmen.Hypnos.Resource;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests.Resource
{
    [Category("Behavior")]
    public class ActivationTests : UpdateFixture
    {
        [UnityTest, Timeout(10000)]
        public IEnumerator ActivationsBeforeStartupRunInOrderAndPreserveManifestsForLaterRequests() => UniTask.ToCoroutine(async () =>
        {
            string first = Save(RawManifest(1));
            string second = Save(RawManifest(2));
            string third = Save(RawManifest(3));
            source.respond = (name, offset, receiver, token) => UniTask.FromResult(Send(receiver, new byte[] { 3 }));
            ResourceManager manager = new ResourceManager(new ResourceConfig(directory, source), storage);
            try
            {
                UniTask<string> activateFirst = ActivateAsync(first);
                UniTask<string> activateSecond = ActivateAsync(second);
                UniTask<ResourceResult> download = manager.DownloadAsync(third, SingleFile);

                Assert.IsTrue((await manager.StartAsync()).IsSuccess);
                Assert.AreEqual(first, await activateFirst);
                Assert.AreEqual(second, await activateSecond);
                Assert.AreEqual(ResourceFailureReason.None, (await download).Failure);
                Assert.AreEqual(second, manager.CurrentVersionId);
                Assert.AreEqual(second, storage.ReadActivation());
            }
            finally
            {
                await manager.EndAsync();
            }

            async UniTask<string> ActivateAsync(string version)
            {
                Assert.AreEqual(ResourceFailureReason.None, (await manager.ActivateAsync(version)).Failure);
                return manager.CurrentVersionId;
            }
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator ReleasingChangedHoldsAllowsActivationAndLateCancellationHasNoEffect() => UniTask.ToCoroutine(async () =>
        {
            string first = Save(RawManifest(1));
            string second = Save(RawManifest(2));
            storage.WriteActivation(first);
            SaveFile(1);
            using CancellationTokenSource late = new CancellationTokenSource();
            ControlledFiles files = new ControlledFiles { beforeReplace = late.Cancel };
            storage = OpenStorage(files);
            ResourceManager manager = new ResourceManager(new ResourceConfig(directory), storage);
            try
            {
                await manager.StartAsync();
                IRawFileHandle held = (await manager.LoadRawFileAsync(AssetId)).Value;
                ActivationResult blocked = await manager.ActivateAsync(second);
                Assert.AreEqual(ResourceFailureReason.ContentHeld, blocked.Failure);
                CollectionAssert.AreEqual(new[] { AssetId }, blocked.HeldAssetIds);
                Assert.AreEqual(first, manager.CurrentVersionId);
                Assert.AreEqual(first, storage.ReadActivation());
                CollectionAssert.AreEqual(new byte[] { 1 }, File.ReadAllBytes(held.Path));

                held.Release();
                Assert.IsTrue((await manager.ActivateAsync(second, late.Token)).IsSuccess);
                Assert.IsTrue(late.IsCancellationRequested);
                Assert.AreEqual(second, manager.CurrentVersionId);
                Assert.AreEqual(second, storage.ReadActivation());

                files.beforeReplace = () => Assert.Fail("The current version was written again.");
                Assert.IsTrue((await manager.ActivateAsync(second)).IsSuccess);
                Assert.AreEqual(1, manager.GetRequiredBytes(second, SingleFile).Value);
            }
            finally
            {
                await manager.EndAsync();
            }
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator CanceledActivationKeepsTheRecordAndConsecutiveCallsTakeEffectInOrder() => UniTask.ToCoroutine(async () =>
        {
            string first = Save(RawManifest(1));
            string second = Save(RawManifest(2));
            storage.WriteActivation(first);
            ResourceManager manager = new ResourceManager(new ResourceConfig(directory), storage);
            try
            {
                await manager.StartAsync();
                ActivationResult canceled = await manager.ActivateAsync(second, new CancellationToken(true));
                Assert.AreEqual(ResourceFailureReason.Canceled, canceled.Failure);
                Assert.AreEqual(first, storage.ReadActivation());
                Assert.AreEqual(first, manager.CurrentVersionId);

                UniTask<ActivationResult> activateSecond = manager.ActivateAsync(second);
                string third = Save(RawManifest(3));
                UniTask<ActivationResult> activateThird = manager.ActivateAsync(third);
                Assert.IsTrue((await activateSecond).IsSuccess);
                Assert.IsTrue((await activateThird).IsSuccess);
                Assert.AreEqual(third, manager.CurrentVersionId);
                Assert.AreEqual(third, storage.ReadActivation());
            }
            finally
            {
                await manager.EndAsync();
            }
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator RestartUsesTheOldRecordUntilReplacementAndTheNewRecordBeforeAndAfterCleanup() => UniTask.ToCoroutine(async () =>
        {
            string first = Save(RawManifest(1));
            string second = Save(RawManifest(2));
            storage.WriteActivation(first);
            string before = null;
            string afterReplacement = null;
            storage = OpenStorage(new ControlledFiles
            {
                beforeReplace = () => before = CopyStorage(),
                afterReplace = () => afterReplacement = CopyStorage()
            });
            ResourceManager manager = new ResourceManager(new ResourceConfig(directory), storage);
            try
            {
                await manager.StartAsync();
                Assert.IsTrue((await manager.ActivateAsync(second)).IsSuccess);
                string afterCleanup = CopyStorage();

                Assert.IsNotNull(before);
                Assert.IsNotNull(afterReplacement);
                await CheckRestartAsync(before, first);
                await CheckRestartAsync(afterReplacement, second);
                await CheckRestartAsync(afterCleanup, second);
            }
            finally
            {
                await manager.EndAsync();
            }

            async UniTask CheckRestartAsync(string copy, string expected)
            {
                ContentStorage snapshot = new ContentStorage(copy, new FileInstallerContent(Path.Combine(copy, "installer")));
                ResourceManager restarted = new ResourceManager(new ResourceConfig(copy), snapshot);
                try
                {
                    Assert.IsTrue((await restarted.StartAsync()).IsSuccess);
                    Assert.AreEqual(expected, restarted.CurrentVersionId);
                    Assert.AreEqual(1, restarted.GetRequiredBytes(expected, SingleFile).Value);
                }
                finally
                {
                    await restarted.EndAsync();
                }
            }
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator FullDiskLeavesThePreviousActivationIntactUntilTheSwitchIsRetried() => UniTask.ToCoroutine(async () =>
        {
            string original = Save(RawManifest(1));
            string target = Save(RawManifest(2));
            storage.WriteActivation(original);
            ControlledFiles files = new ControlledFiles { beforeReplace = () => throw new IOException("Disk full", 39) };
            storage = OpenStorage(files);
            ResourceManager manager = new ResourceManager(new ResourceConfig(directory), storage);
            try
            {
                await manager.StartAsync();
                Assert.AreEqual(ResourceFailureReason.InsufficientSpace, (await manager.ActivateAsync(target)).Failure);
                Assert.AreEqual(original, manager.CurrentVersionId);
                Assert.AreEqual(original, storage.ReadActivation());

                files.beforeReplace = null;
                Assert.IsTrue((await manager.ActivateAsync(target)).IsSuccess);
                Assert.AreEqual(target, manager.CurrentVersionId);
                Assert.AreEqual(target, storage.ReadActivation());
            }
            finally
            {
                await manager.EndAsync();
            }
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator AWriteFailureIdentifiesTheTargetAndKeepsThePreviousVersionUsableUntilRetry() => UniTask.ToCoroutine(async () =>
        {
            string first = Save(RawManifest(1));
            string target = Save(RawManifest(2));
            storage.WriteActivation(first);
            SaveFile(1);
            ControlledFiles files = new ControlledFiles { beforeReplace = () => throw new IOException("Replacement failed") };
            storage = OpenStorage(files);
            ResourceManager manager = new ResourceManager(new ResourceConfig(directory), storage);
            try
            {
                await manager.StartAsync();
                Exception failure = await CaptureAsync(manager.ActivateAsync(target));
                StringAssert.Contains(target, failure.Message);
                Assert.AreEqual(first, manager.CurrentVersionId);
                Assert.AreEqual(first, storage.ReadActivation());
                IRawFileHandle original = (await manager.LoadRawFileAsync(AssetId)).Value;
                CollectionAssert.AreEqual(new byte[] { 1 }, File.ReadAllBytes(original.Path));
                original.Release();

                files.beforeReplace = null;
                Assert.IsTrue((await manager.ActivateAsync(target)).IsSuccess);
                Assert.AreEqual(target, manager.CurrentVersionId);
                Assert.AreEqual(target, storage.ReadActivation());
            }
            finally
            {
                await manager.EndAsync();
            }
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator APartlyDownloadedVersionKeepsUnchangedHandlesAndUsesOnlyItsOwnFiles() => UniTask.ToCoroutine(async () =>
        {
            ContentFile held = SaveFile(1);
            ContentFile ready = RawManifest(2).Files.Values.Single();
            ContentFile missing = RawManifest(3).Files.Values.Single();
            ManifestEntry unchanged = new ManifestEntry("Data/held", ContentKind.RawFile, held.Hash);
            string first = Save(new ContentManifest(new[] { held }, new[]
            {
                unchanged,
                new ManifestEntry(AssetId, ContentKind.RawFile, held.Hash),
                new ManifestEntry("Data/later", ContentKind.RawFile, held.Hash)
            }));
            storage.WriteActivation(first);
            string next = Save(new ContentManifest(new[] { held, ready, missing }, new[]
            {
                unchanged,
                new ManifestEntry(AssetId, ContentKind.RawFile, ready.Hash),
                new ManifestEntry("Data/later", ContentKind.RawFile, missing.Hash)
            }));
            source.respond = (name, offset, receiver, token) => UniTask.FromResult(Send(receiver, new byte[] { 2 }));
            ResourceManager manager = new ResourceManager(new ResourceConfig(directory, source), storage);
            try
            {
                await manager.StartAsync();
                IRawFileHandle handle = (await manager.LoadRawFileAsync(unchanged.AssetId)).Value;
                Assert.IsTrue((await manager.DownloadAsync(next, SingleFile)).IsSuccess);
                Assert.AreEqual(first, manager.CurrentVersionId);
                IRawFileHandle original = (await manager.LoadRawFileAsync(AssetId)).Value;
                CollectionAssert.AreEqual(new byte[] { 1 }, File.ReadAllBytes(original.Path));
                original.Release();

                Assert.IsTrue((await manager.ActivateAsync(next)).IsSuccess);
                Assert.AreEqual(next, manager.CurrentVersionId);
                CollectionAssert.AreEqual(new byte[] { 1 }, File.ReadAllBytes(handle.Path));
                IRawFileHandle replacement = (await manager.LoadRawFileAsync(AssetId)).Value;
                CollectionAssert.AreEqual(new byte[] { 2 }, File.ReadAllBytes(replacement.Path));
                Assert.AreEqual(ResourceFailureReason.NotDownloaded, (await manager.LoadRawFileAsync("Data/later")).Failure);
                Assert.AreEqual(ResourceFailureReason.TypeMismatch, (await manager.LoadAssetAsync<GameObject>("Data/later")).Failure);
                Assert.AreEqual(0, manager.GetRequiredBytes(next, SingleFile).Value);
                Assert.AreEqual(1, manager.GetRequiredBytes(next, new DownloadScope(new[] { "Data/later" })).Value);
                Assert.AreEqual(1, source.calls.Count);
            }
            finally
            {
                await manager.EndAsync();
            }
        });

        private ContentFile SaveFile(byte value)
        {
            ContentFile file = RawManifest(value).Files.Values.Single();
            using (Stream stream = storage.OpenPartial(file.Hash, 0))
            {
                stream.WriteByte(value);
            }
            Assert.AreEqual(ResourceFailureReason.None, storage.CommitPartial(file));
            return file;
        }
    }
}

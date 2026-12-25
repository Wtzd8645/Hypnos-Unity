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
    public class ActivationTest : UpdateTestBase
    {
        [UnityTest, Timeout(10000)]
        public IEnumerator ActivationsBeforeStartupRunInOrderAndPreserveManifestsForLaterRequests() => UniTask.ToCoroutine(async () =>
        {
            string first = Save(RawManifest(1));
            string second = Save(RawManifest(2));
            string third = Save(RawManifest(3));
            source.respond = (name, offset, receiver, token) => UniTask.FromResult(Send(receiver, new byte[] { 3 }));
            ResourceModule module = new ResourceModule(new ResourceOptions(directory, source), storage);
            try
            {
                UniTask<string> activateFirst = ActivateAsync(first);
                UniTask<string> activateSecond = ActivateAsync(second);
                UniTask<ResourceResult> download = module.DownloadAsync(third, SingleFile);

                Assert.IsTrue((await module.StartAsync()).IsSuccess);
                Assert.AreEqual(first, await activateFirst);
                Assert.AreEqual(second, await activateSecond);
                Assert.AreEqual(ResourceFailure.None, (await download).Failure);
                Assert.AreEqual(second, module.CurrentVersionId);
                Assert.AreEqual(second, storage.ReadActivation());
            }
            finally
            {
                await module.EndAsync();
            }

            async UniTask<string> ActivateAsync(string version)
            {
                Assert.AreEqual(ResourceFailure.None, (await module.ActivateAsync(version)).Failure);
                return module.CurrentVersionId;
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
            ResourceModule module = new ResourceModule(new ResourceOptions(directory), storage);
            try
            {
                await module.StartAsync();
                IRawFileHandle held = (await module.LoadRawFileAsync(AssetId)).Value;
                ActivationResult blocked = await module.ActivateAsync(second);
                Assert.AreEqual(ResourceFailure.ContentHeld, blocked.Failure);
                CollectionAssert.AreEqual(new[] { AssetId }, blocked.HeldAssetIds);
                Assert.AreEqual(first, module.CurrentVersionId);
                Assert.AreEqual(first, storage.ReadActivation());
                CollectionAssert.AreEqual(new byte[] { 1 }, File.ReadAllBytes(held.Path));

                held.Release();
                Assert.IsTrue((await module.ActivateAsync(second, late.Token)).IsSuccess);
                Assert.IsTrue(late.IsCancellationRequested);
                Assert.AreEqual(second, module.CurrentVersionId);
                Assert.AreEqual(second, storage.ReadActivation());

                files.beforeReplace = () => Assert.Fail("The current version was written again.");
                Assert.IsTrue((await module.ActivateAsync(second)).IsSuccess);
                Assert.AreEqual(1, module.GetRequiredBytes(second, SingleFile).Value);
            }
            finally
            {
                await module.EndAsync();
            }
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator CanceledActivationKeepsTheRecordAndConsecutiveCallsTakeEffectInOrder() => UniTask.ToCoroutine(async () =>
        {
            string first = Save(RawManifest(1));
            string second = Save(RawManifest(2));
            storage.WriteActivation(first);
            ResourceModule module = new ResourceModule(new ResourceOptions(directory), storage);
            try
            {
                await module.StartAsync();
                ActivationResult canceled = await module.ActivateAsync(second, new CancellationToken(true));
                Assert.AreEqual(ResourceFailure.Canceled, canceled.Failure);
                Assert.AreEqual(first, storage.ReadActivation());
                Assert.AreEqual(first, module.CurrentVersionId);

                UniTask<ActivationResult> activateSecond = module.ActivateAsync(second);
                string third = Save(RawManifest(3));
                UniTask<ActivationResult> activateThird = module.ActivateAsync(third);
                Assert.IsTrue((await activateSecond).IsSuccess);
                Assert.IsTrue((await activateThird).IsSuccess);
                Assert.AreEqual(third, module.CurrentVersionId);
                Assert.AreEqual(third, storage.ReadActivation());
            }
            finally
            {
                await module.EndAsync();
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
            ResourceModule module = new ResourceModule(new ResourceOptions(directory), storage);
            try
            {
                await module.StartAsync();
                Assert.IsTrue((await module.ActivateAsync(second)).IsSuccess);
                string afterCleanup = CopyStorage();

                Assert.IsNotNull(before);
                Assert.IsNotNull(afterReplacement);
                await CheckRestartAsync(before, first);
                await CheckRestartAsync(afterReplacement, second);
                await CheckRestartAsync(afterCleanup, second);
            }
            finally
            {
                await module.EndAsync();
            }

            async UniTask CheckRestartAsync(string copy, string expected)
            {
                ContentStorage snapshot = new ContentStorage(copy, new FileInstallerContent(Path.Combine(copy, "installer")));
                ResourceModule restarted = new ResourceModule(new ResourceOptions(copy), snapshot);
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
            ResourceModule module = new ResourceModule(new ResourceOptions(directory), storage);
            try
            {
                await module.StartAsync();
                Assert.AreEqual(ResourceFailure.InsufficientSpace, (await module.ActivateAsync(target)).Failure);
                Assert.AreEqual(original, module.CurrentVersionId);
                Assert.AreEqual(original, storage.ReadActivation());

                files.beforeReplace = null;
                Assert.IsTrue((await module.ActivateAsync(target)).IsSuccess);
                Assert.AreEqual(target, module.CurrentVersionId);
                Assert.AreEqual(target, storage.ReadActivation());
            }
            finally
            {
                await module.EndAsync();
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
            ResourceModule module = new ResourceModule(new ResourceOptions(directory), storage);
            try
            {
                await module.StartAsync();
                Exception failure = await CaptureAsync(module.ActivateAsync(target));
                StringAssert.Contains(target, failure.Message);
                Assert.AreEqual(first, module.CurrentVersionId);
                Assert.AreEqual(first, storage.ReadActivation());
                IRawFileHandle original = (await module.LoadRawFileAsync(AssetId)).Value;
                CollectionAssert.AreEqual(new byte[] { 1 }, File.ReadAllBytes(original.Path));
                original.Release();

                files.beforeReplace = null;
                Assert.IsTrue((await module.ActivateAsync(target)).IsSuccess);
                Assert.AreEqual(target, module.CurrentVersionId);
                Assert.AreEqual(target, storage.ReadActivation());
            }
            finally
            {
                await module.EndAsync();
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
            ResourceModule module = new ResourceModule(new ResourceOptions(directory, source), storage);
            try
            {
                await module.StartAsync();
                IRawFileHandle handle = (await module.LoadRawFileAsync(unchanged.AssetId)).Value;
                Assert.IsTrue((await module.DownloadAsync(next, SingleFile)).IsSuccess);
                Assert.AreEqual(first, module.CurrentVersionId);
                IRawFileHandle original = (await module.LoadRawFileAsync(AssetId)).Value;
                CollectionAssert.AreEqual(new byte[] { 1 }, File.ReadAllBytes(original.Path));
                original.Release();

                Assert.IsTrue((await module.ActivateAsync(next)).IsSuccess);
                Assert.AreEqual(next, module.CurrentVersionId);
                CollectionAssert.AreEqual(new byte[] { 1 }, File.ReadAllBytes(handle.Path));
                IRawFileHandle replacement = (await module.LoadRawFileAsync(AssetId)).Value;
                CollectionAssert.AreEqual(new byte[] { 2 }, File.ReadAllBytes(replacement.Path));
                Assert.AreEqual(ResourceFailure.NotDownloaded, (await module.LoadRawFileAsync("Data/later")).Failure);
                Assert.AreEqual(ResourceFailure.TypeMismatch, (await module.LoadAssetAsync<GameObject>("Data/later")).Failure);
                Assert.AreEqual(0, module.GetRequiredBytes(next, SingleFile).Value);
                Assert.AreEqual(1, module.GetRequiredBytes(next, new DownloadScope(new[] { "Data/later" })).Value);
                Assert.AreEqual(1, source.calls.Count);
            }
            finally
            {
                await module.EndAsync();
            }
        });

        private ContentFile SaveFile(byte value)
        {
            ContentFile file = RawManifest(value).Files.Values.Single();
            using (Stream stream = storage.OpenPartial(file.Hash, 0))
            {
                stream.WriteByte(value);
            }
            Assert.AreEqual(ResourceFailure.None, storage.CommitPartial(file));
            return file;
        }
    }
}

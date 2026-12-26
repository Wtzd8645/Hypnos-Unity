using System;
using System.Collections;
using System.Collections.Generic;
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
    public class DownloadTests : UpdateFixture
    {
        [UnityTest, Timeout(10000)]
        public IEnumerator SelectionValidatesTheWholeUnionAndCountsEachDependencyAndMissingFileOnce() => UniTask.ToCoroutine(async () =>
        {
            Dictionary<string, byte[]> published = new Dictionary<string, byte[]>();
            ContentFile Bundle(byte value, string tag, params string[] dependencies)
            {
                byte[] bytes = { value, value };
                string hash = ContentHash.Compute(bytes);
                published.Add(hash, bytes);
                return new ContentFile(hash, bytes.Length, ContentFileKind.Bundle, 1,
                    dependencies: dependencies, tags: tag == null ? null : new[] { tag });
            }

            ContentFile shared = Bundle(1, null);
            ContentFile middle = Bundle(2, null, shared.Hash);
            ContentFile tagged = Bundle(3, "map", middle.Hash, shared.Hash);
            ContentFile explicitFile = Bundle(4, null, shared.Hash);
            ContentFile unrelated = Bundle(5, "other");
            string version = Save(new ContentManifest(new[] { shared, middle, tagged, explicitFile, unrelated },
                new[] { new ManifestEntry("Map/a.asset", ContentKind.Asset, tagged.Hash, "a"),
                    new ManifestEntry("Map/b.asset", ContentKind.Asset, explicitFile.Hash, "b") }));
            source.respond = (name, offset, receiver, token) => UniTask.FromResult(Send(receiver, published[name], offset));
            ResourceManager manager = new ResourceManager(new ResourceConfig(directory, source), storage);
            await manager.StartAsync();
            foreach (DownloadScope invalid in new[] { new DownloadScope(new[] { "Map/missing" }, new[] { "map" }),
                new DownloadScope(new[] { "Map/b.asset" }, new[] { "absent" }) })
            {
                Assert.AreEqual(ResourceFailureReason.ContentNotFound, manager.GetRequiredBytes(version, invalid).Failure);
                Assert.AreEqual(ResourceFailureReason.ContentNotFound, (await manager.DownloadAsync(version, invalid)).Failure);
                Assert.IsEmpty(source.calls);
            }
            DownloadScope scope = new DownloadScope(new[] { "Map/b.asset" }, new[] { "map" });
            Assert.AreEqual(8, manager.GetRequiredBytes(version, scope).Value);
            Assert.IsTrue((await manager.DownloadAsync(version, scope)).IsSuccess);
            string[] expected = { tagged.Hash, explicitFile.Hash, middle.Hash, shared.Hash };
            CollectionAssert.AreEquivalent(expected, source.calls.Select(call => call.name));
            foreach (string hash in expected)
            {
                CollectionAssert.AreEqual(published[hash], File.ReadAllBytes(storage.GetLocation(hash)));
            }
            Assert.IsNull(manager.CurrentVersionId);
            Assert.AreEqual(0, manager.GetRequiredBytes(version, scope).Value);
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator AnInterruptionResumesInPlaceAndAfterRestartAndShortCompletionConsumesARetry() => UniTask.ToCoroutine(async () =>
        {
            byte[] data = { 2, 7, 8, 9, 1 };
            string hash = ContentHash.Compute(data);
            string version = Save(RawManifest(data));
            ResourceConfig config = new ResourceConfig(directory, source, retryCount: 1);
            ResourceManager manager = new ResourceManager(config, storage);
            await manager.StartAsync();
            source.respond = (name, offset, receiver, token) =>
            {
                if (source.calls.Count >= 4)
                {
                    return UniTask.FromResult(Send(receiver, data, offset));
                }
                receiver.Begin(offset);
                receiver.Write(data, (int)offset, 1);
                return UniTask.FromResult(source.calls.Count == 1
                    ? ContentSourceResult.TemporaryFailure : ContentSourceResult.Completed);
            };
            Assert.AreEqual(ResourceFailureReason.DownloadFailed, (await manager.DownloadAsync(version, SingleFile)).Failure);
            Assert.IsFalse(storage.IsLocal(hash));
            Assert.AreEqual(3, manager.GetRequiredBytes(version, SingleFile).Value);
            string copy = CopyStorage();
            ResourceManager restarted = new ResourceManager(new ResourceConfig(copy, source, retryCount: 1),
                new ContentStorage(copy, new FileInstallerContent(Path.Combine(copy, "installer"))));
            await restarted.StartAsync();
            Assert.AreEqual(3, restarted.GetRequiredBytes(version, SingleFile).Value);
            Assert.IsTrue((await restarted.DownloadAsync(version, SingleFile)).IsSuccess);
            CollectionAssert.AreEqual(new long[] { 0, 1, 2, 3 }, source.calls.Select(call => call.offset));
            CollectionAssert.AreEqual(data, File.ReadAllBytes(Path.Combine(copy, "Hypnos.Resource", "completed", hash)));
            Assert.IsTrue((await manager.DownloadAsync(version, SingleFile)).IsSuccess);
            Assert.AreEqual((hash, 2L), source.calls.Last());
            CollectionAssert.AreEqual(data, File.ReadAllBytes(storage.GetLocation(hash)));
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator ARejectedOffsetConsumesARetryAndDiscardsThePrefix() => UniTask.ToCoroutine(async () =>
        {
            byte[] bytes = { 4, 5, 6 };
            string version = Save(RawManifest(bytes));
            string hash = ContentHash.Compute(bytes);
            ResourceManager manager = new ResourceManager(new ResourceConfig(directory, source, retryCount: 1), storage);
            await manager.StartAsync();
            source.respond = (name, offset, receiver, token) =>
            {
                if (source.calls.Count == 1)
                {
                    Send(receiver, new byte[] { 0 });
                    return UniTask.FromResult(ContentSourceResult.TemporaryFailure);
                }
                if (source.calls.Count == 2 || source.calls.Count == 3)
                {
                    return UniTask.FromResult(ContentSourceResult.OffsetUnavailable);
                }
                return UniTask.FromResult(Send(receiver, bytes));
            };
            Assert.AreEqual(ResourceFailureReason.DownloadFailed, (await manager.DownloadAsync(version, SingleFile)).Failure);
            Assert.AreEqual(3, manager.GetRequiredBytes(version, SingleFile).Value);
            using (Stream stream = storage.OpenPartial(hash, 0))
            {
                stream.WriteByte(1);
            }
            Assert.IsTrue((await manager.DownloadAsync(version, SingleFile)).IsSuccess);
            CollectionAssert.AreEqual(new long[] { 0, 1, 1, 0 }, source.calls.Select(call => call.offset));
            CollectionAssert.AreEqual(bytes, File.ReadAllBytes(storage.GetLocation(hash)));
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator OversizedAndDamagedFilesAreDiscardedAndFullPartialsAreVerifiedBeforeFetching() => UniTask.ToCoroutine(async () =>
        {
            byte[] bytes = { 7, 8 };
            string version = Save(RawManifest(bytes));
            string hash = ContentHash.Compute(bytes);
            ResourceManager manager = new ResourceManager(new ResourceConfig(directory, source, retryCount: 1), storage);
            await manager.StartAsync();
            void Seed(params byte[] partial)
            {
                using Stream stream = storage.OpenPartial(hash, 0);
                stream.Write(partial, 0, partial.Length);
            }

            Seed(1, 2, 3);
            source.respond = (name, offset, receiver, token) => UniTask.FromResult(Send(receiver,
                source.calls.Count == 1 ? new byte[] { 1, 2, 3 } : new byte[] { 1, 2 }));
            Assert.AreEqual(2, manager.GetRequiredBytes(version, SingleFile).Value);
            Assert.AreEqual(ResourceFailureReason.FileDamaged, (await manager.DownloadAsync(version, SingleFile)).Failure);
            CollectionAssert.AreEqual(new long[] { 0, 0 }, source.calls.Select(call => call.offset));
            Assert.IsFalse(storage.IsLocal(hash));
            Assert.AreEqual(2, manager.GetRequiredBytes(version, SingleFile).Value);
            Seed(bytes);
            Assert.IsTrue((await manager.DownloadAsync(version, SingleFile)).IsSuccess);
            Assert.AreEqual(2, source.calls.Count);
            CollectionAssert.AreEqual(bytes, File.ReadAllBytes(storage.GetLocation(hash)));

            byte[] corrected = { 3, 4 };
            source.calls.Clear();
            source.respond = (name, offset, receiver, token) => UniTask.FromResult(Send(receiver,
                source.calls.Count == 1 ? new byte[] { 0, 0 } : corrected, offset));
            Assert.IsTrue((await manager.DownloadAsync(Save(RawManifest(corrected)), SingleFile)).IsSuccess);
            CollectionAssert.AreEqual(new long[] { 0, 0 }, source.calls.Select(call => call.offset));
            CollectionAssert.AreEqual(corrected, File.ReadAllBytes(storage.GetLocation(ContentHash.Compute(corrected))));
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator InvalidOrMissingStartThrowsBeforeWritingOrRetrying() => UniTask.ToCoroutine(async () =>
        {
            byte[] data = { 3, 4, 5 };
            string version = Save(RawManifest(data));
            string hash = ContentHash.Compute(data);
            ResourceManager manager = new ResourceManager(new ResourceConfig(directory, source, retryCount: 2), storage);
            await manager.StartAsync();
            using (Stream stream = storage.OpenPartial(hash, 0))
            {
                stream.WriteByte(data[0]);
            }
            source.respond = (name, offset, receiver, token) =>
            {
                switch (source.calls.Count)
                {
                    case 1:
                        receiver.Begin(2);
                        break;
                    case 2:
                        receiver.Write(data, 0, 1);
                        break;
                    case 3:
                        break;
                    default:
                        return UniTask.FromResult(Send(receiver, data, offset));
                }
                return UniTask.FromResult(ContentSourceResult.Completed);
            };
            for (int i = 1; i <= 3; i++)
            {
                Exception error = await CaptureAsync(manager.DownloadAsync(version, SingleFile));
                StringAssert.Contains(hash, error.Message);
                Assert.AreEqual(i, source.calls.Count);
                Assert.AreEqual(2, manager.GetRequiredBytes(version, SingleFile).Value);
                CollectionAssert.AreEqual(new byte[] { 3 }, File.ReadAllBytes(Path.Combine(directory, "Hypnos.Resource", "partial", hash)));
            }
            Assert.IsTrue((await manager.DownloadAsync(version, SingleFile)).IsSuccess);
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator SourceExceptionsKeepRestartedAndAppendedBytesForTheNextRequest() => UniTask.ToCoroutine(async () =>
        {
            byte[] data = { 3, 4, 5, 6 };
            string hash = ContentHash.Compute(data);
            string version = Save(RawManifest(data));
            ResourceManager manager = new ResourceManager(new ResourceConfig(directory, source, retryCount: 2), storage);
            await manager.StartAsync();
            using (Stream stream = storage.OpenPartial(hash, 0))
            {
                stream.WriteByte(9);
            }
            source.respond = (name, offset, receiver, token) =>
            {
                if (source.calls.Count == 1)
                {
                    receiver.Begin(0);
                    receiver.Write(data, 0, 2);
                    throw new IOException("Source failure", 112);
                }
                if (source.calls.Count == 2)
                {
                    receiver.Begin(offset);
                    receiver.Write(data, (int)offset, 1);
                    throw new InvalidOperationException();
                }
                return UniTask.FromResult(Send(receiver, data, offset));
            };

            for (int i = 1; i <= 2; i++)
            {
                Exception error = await CaptureAsync(manager.DownloadAsync(version, SingleFile));
                StringAssert.Contains(hash, error.Message);
                Assert.AreEqual(i, source.calls.Count);
                Assert.AreEqual(3 - i, manager.GetRequiredBytes(version, SingleFile).Value);
            }
            Assert.IsTrue((await manager.DownloadAsync(version, SingleFile)).IsSuccess);
            CollectionAssert.AreEqual(new long[] { 1, 2, 3 }, source.calls.Select(call => call.offset));
            CollectionAssert.AreEqual(data, File.ReadAllBytes(storage.GetLocation(hash)));
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator FullDiskOnWriteAndClosePreservesThePrefixForANewRequest() => UniTask.ToCoroutine(async () =>
        {
            byte[] data = { 2, 4, 6 };
            string hash = ContentHash.Compute(data);
            string version = Save(RawManifest(data));
            storage.WriteActivation(version);
            using (Stream partial = storage.OpenPartial(hash, 0))
            {
                partial.WriteByte(data[0]);
            }
            ControlledFiles failing = new ControlledFiles
            {
                writeError = new IOException("Write failed", 112),
                closeError = new IOException("Close failed", 112)
            };
            ResourceConfig config = new ResourceConfig(directory, source, retryCount: 2);
            ResourceManager manager = new ResourceManager(config, OpenStorage(failing));
            source.respond = (name, offset, receiver, token) => UniTask.FromResult(Send(receiver, data, offset));
            try
            {
                await manager.StartAsync();
                Assert.AreEqual(ResourceFailureReason.InsufficientSpace, (await manager.DownloadAsync(version, SingleFile)).Failure);
                Assert.AreEqual(version, manager.CurrentVersionId);
                Assert.AreEqual(2, manager.GetRequiredBytes(version, SingleFile).Value);
                Assert.AreEqual(1, source.calls.Count);
                failing.writeError = null;
                failing.closeError = null;
                Assert.IsTrue((await manager.DownloadAsync(version, SingleFile)).IsSuccess);
                CollectionAssert.AreEqual(new[] { (hash, 1L), (hash, 1L) }, source.calls);
                CollectionAssert.AreEqual(data, File.ReadAllBytes(storage.GetLocation(hash)));
            }
            finally
            {
                await manager.EndAsync();
            }
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator AFailedCloseDoesNotHideAnUnrelatedWriteFailureOrTheFileName() => UniTask.ToCoroutine(async () =>
        {
            byte[] data = { 1, 3 };
            string version = Save(RawManifest(data));
            ControlledFiles failing = new ControlledFiles
            {
                writeError = new IOException("Unexpected write failure"),
                closeError = new IOException("Disk full", 112)
            };
            ResourceConfig config = new ResourceConfig(directory, source, retryCount: 2);
            ResourceManager manager = new ResourceManager(config, OpenStorage(failing));
            source.respond = (name, offset, receiver, token) => UniTask.FromResult(Send(receiver, data));
            try
            {
                await manager.StartAsync();
                Exception failure = await CaptureAsync(manager.DownloadAsync(version, SingleFile));
                StringAssert.Contains(ContentHash.Compute(data), failure.Message);
                CollectionAssert.AreEquivalent(new[] { failing.writeError, failing.closeError },
                    ((AggregateException)failure).Flatten().InnerExceptions);
                Assert.AreEqual(1, source.calls.Count);
            }
            finally
            {
                await manager.EndAsync();
            }
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator AFailedWriteIsNotRetriedAndIsDistinguishedFromASourceError() => UniTask.ToCoroutine(async () =>
        {
            byte[] data = { 6, 7, 8 };
            string version = Save(RawManifest(data));
            ResourceConfig config = new ResourceConfig(directory, source, retryCount: 2);
            ControlledFiles failing = new ControlledFiles { writeError = new IOException("Disk full", 112) };
            ResourceManager manager = new ResourceManager(config, OpenStorage(failing));
            await manager.StartAsync();
            source.respond = (name, offset, receiver, token) => UniTask.FromResult(Send(receiver, data));
            Assert.AreEqual(ResourceFailureReason.InsufficientSpace, (await manager.DownloadAsync(version, SingleFile)).Failure);
            Assert.AreEqual(1, source.calls.Count);
            Assert.AreNotEqual(Thread.CurrentThread.ManagedThreadId, failing.writeThread);
            failing.writeError = new InvalidOperationException("Unexpected write failure");
            Exception failure = await CaptureAsync(manager.DownloadAsync(version, SingleFile));
            StringAssert.Contains(ContentHash.Compute(data), failure.Message);
            Assert.AreSame(failing.writeError, failure.InnerException);
            Assert.AreEqual(2, source.calls.Count);
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator SharedProgressKeepsAllResumedBytesDuringVerificationAndAfterTheFileMoves() => UniTask.ToCoroutine(async () =>
        {
            byte[] data = { 1, 2, 3, 4 };
            string hash = ContentHash.Compute(data);
            string version = Save(RawManifest(data));
            using (Stream partial = storage.OpenPartial(hash, 0))
            {
                partial.Write(data, 0, 2);
            }
            using ManualResetEventSlim verifying = new ManualResetEventSlim();
            using ManualResetEventSlim allowMove = new ManualResetEventSlim();
            using ManualResetEventSlim allowReturn = new ManualResetEventSlim();
            ControlledFiles files = new ControlledFiles();
            files.beforeReplace = () =>
            {
                verifying.Set();
                if (!allowMove.Wait(TimeSpan.FromSeconds(4)))
                {
                    throw new TimeoutException("Verification was not released.");
                }
            };
            files.afterReplace = () =>
            {
                if (!allowReturn.Wait(TimeSpan.FromSeconds(4)))
                {
                    throw new TimeoutException("Commit was not released.");
                }
            };
            UniTaskCompletionSource deliver = new UniTaskCompletionSource();
            source.respond = async (name, offset, receiver, token) =>
            {
                await deliver.Task;
                return Send(receiver, data, offset);
            };
            storage = OpenStorage(files);
            ResourceManager manager = new ResourceManager(new ResourceConfig(directory, source), storage);
            await manager.StartAsync();
            List<long> resumed = new List<long>();
            List<long> shared = new List<long>();
            UniTask<ResourceResult> first = manager.DownloadAsync(version, SingleFile, progress: p => resumed.Add(p.CompletedBytes));
            UniTask<ResourceResult> second = manager.DownloadAsync(version, SingleFile, progress: p => shared.Add(p.CompletedBytes));
            UniTask<(ResourceResult, ResourceResult)> downloads = UniTask.WhenAll(first, second);
            deliver.TrySetResult();
            (ResourceResult first, ResourceResult second) results;
            try
            {
                await UniTask.WaitUntil(() => verifying.IsSet && resumed.Contains(4) && shared.Contains(4))
                    .Timeout(TimeSpan.FromSeconds(3));
                Assert.IsFalse(storage.IsLocal(hash));
                Assert.AreEqual(0, manager.GetRequiredBytes(version, SingleFile).Value);
                allowMove.Set();
                await UniTask.WaitUntil(() => storage.IsLocal(hash)).Timeout(TimeSpan.FromSeconds(3));
                Assert.IsFalse(storage.HasPartial(hash));
                // Let both requests report while the worker still holds the commit result.
                await UniTask.NextFrame(PlayerLoopTiming.LastPostLateUpdate);
                Assert.AreEqual(UniTaskStatus.Pending, downloads.Status);
                Assert.AreEqual(0, manager.GetRequiredBytes(version, SingleFile).Value);
                Assert.AreEqual(4, resumed.Last(), $"Resumed progress: {string.Join(", ", resumed)}");
                Assert.AreEqual(4, shared.Last(), $"Shared progress: {string.Join(", ", shared)}");
            }
            finally
            {
                allowMove.Set();
                allowReturn.Set();
                try
                {
                    results = await downloads;
                }
                finally
                {
                    await manager.EndAsync();
                }
            }
            Assert.IsTrue(results.first.IsSuccess);
            Assert.IsTrue(results.second.IsSuccess);
            Assert.That(resumed, Is.Ordered);
            Assert.That(shared, Is.Ordered);
            CollectionAssert.AreEqual(new[] { (hash, 2L) }, source.calls);
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator AZeroStartReplacesThePrefixAndVerifiedContentIsReusedAcrossVersions() => UniTask.ToCoroutine(async () =>
        {
            byte[] bytes = { 7, 8, 9 };
            string hash = ContentHash.Compute(bytes);
            string version = Save(RawManifest(bytes));
            ContentFile file = new ContentFile(hash, bytes.Length, ContentFileKind.RawFile, tags: new[] { "other" });
            string other = Save(new ContentManifest(new[] { file },
                new[] { new ManifestEntry(AssetId, ContentKind.RawFile, hash) }));
            using (Stream stream = storage.OpenPartial(hash, 0))
            {
                stream.WriteByte(1);
            }
            ResourceManager manager = new ResourceManager(new ResourceConfig(directory, source, retryCount: 1), storage);
            await manager.StartAsync();
            source.respond = (name, offset, receiver, token) => UniTask.FromResult(Send(receiver, bytes));
            Assert.IsTrue((await manager.DownloadAsync(version, SingleFile)).IsSuccess);
            Assert.AreEqual(0, manager.GetRequiredBytes(other, SingleFile).Value);
            Assert.IsTrue((await manager.DownloadAsync(other, SingleFile)).IsSuccess);
            CollectionAssert.AreEqual(new long[] { 1 }, source.calls.Select(call => call.offset));
            CollectionAssert.AreEqual(bytes, File.ReadAllBytes(storage.GetLocation(hash)));
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator ACompleteEmptyPartialNeedsNoSource() => UniTask.ToCoroutine(async () =>
        {
            byte[] data = Array.Empty<byte>();
            string hash = ContentHash.Compute(data);
            string version = Save(RawManifest(data));
            ResourceManager manager = new ResourceManager(new ResourceConfig(directory, source), storage);
            await manager.StartAsync();
            source.respond = (name, offset, receiver, token) => UniTask.FromResult(Send(receiver, data));
            using (storage.OpenPartial(hash, 0))
            {
            }
            Assert.IsTrue((await manager.DownloadAsync(version, SingleFile)).IsSuccess);
            Assert.IsEmpty(source.calls);
            Assert.IsTrue(storage.IsLocal(hash));
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator RepeatedInterruptionsExhaustRetriesWithoutChangingTheActiveManifest() => UniTask.ToCoroutine(async () =>
        {
            string original = Save(RawManifest(5));
            storage.WriteActivation(original);
            string target = Save(RawManifest(6, 7));
            source.respond = (name, offset, receiver, token) =>
            {
                if (offset == 0)
                {
                    Send(receiver, new byte[] { 6 });
                }
                return UniTask.FromResult(ContentSourceResult.TemporaryFailure);
            };
            ResourceManager manager = new ResourceManager(new ResourceConfig(directory, source, retryCount: 2), storage);
            await manager.StartAsync();
            Assert.AreEqual(ResourceFailureReason.DownloadFailed, (await manager.DownloadAsync(target, SingleFile)).Failure);
            CollectionAssert.AreEqual(new long[] { 0, 1, 1 }, source.calls.Select(call => call.offset));
            Assert.AreEqual(original, manager.CurrentVersionId);
            Assert.AreEqual(1, manager.GetRequiredBytes(target, SingleFile).Value);
        });
    }
}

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
    public class DownloadQueueTests : UpdateFixture
    {
        [UnityTest, Timeout(10000)]
        public IEnumerator QueuedFilesUseTheHighestRemainingPriorityThenRequestOrderWithoutPreemption() => UniTask.ToCoroutine(async () =>
        {
            Dictionary<string, byte[]> data = new Dictionary<string, byte[]>();
            Dictionary<string, UniTaskCompletionSource> gates = new Dictionary<string, UniTaskCompletionSource>();
            string[] versions = new string[5];
            string[] hashes = new string[5];
            for (byte i = 0; i < versions.Length; i++)
            {
                byte[] bytes = { i };
                hashes[i] = ContentHash.Compute(bytes);
                data.Add(hashes[i], bytes);
                gates.Add(hashes[i], new UniTaskCompletionSource());
                versions[i] = Save(RawManifest(bytes));
            }

            source.respond = async (name, offset, receiver, token) =>
            {
                await gates[name].Task.AttachExternalCancellation(token);
                return Send(receiver, data[name]);
            };
            ResourceManager manager = new ResourceManager(new ResourceConfig(directory, source, maxConcurrentDownloads: 2), storage);
            await manager.StartAsync();
            UniTask<ResourceResult> first = manager.DownloadAsync(versions[0], SingleFile);
            UniTask<ResourceResult> second = manager.DownloadAsync(versions[1], SingleFile);
            await UniTask.WaitUntil(() => source.calls.Count >= 2);
            UniTask<ResourceResult> low = manager.DownloadAsync(versions[2], SingleFile, -1);
            UniTask<ResourceResult> earlier = manager.DownloadAsync(versions[3], SingleFile, 1);
            UniTask<ResourceResult> later = manager.DownloadAsync(versions[4], SingleFile, 1);
            UniTask<ResourceResult> high = manager.DownloadAsync(versions[2], SingleFile, 2);
            int[] order = { 0, 1, 2, 3, 4 };
            foreach (int index in order)
            {
                if (index < 3)
                {
                    Assert.AreEqual(2 + index, source.calls.Count);
                    gates[hashes[index]].TrySetResult();
                    await UniTask.WaitUntil(() => source.calls.Count >= 3 + index);
                }
                else
                {
                    gates[hashes[index]].TrySetResult();
                }
            }
            foreach (ResourceResult result in await UniTask.WhenAll(new[] { first, second, low, earlier, later, high }))
            {
                Assert.IsTrue(result.IsSuccess);
            }
            CollectionAssert.AreEqual(hashes, source.calls.Select(call => call.name));
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator CancelingOneWaiterKeepsTheSharedTransferAndAnExceptionReachesEveryRemainingWaiter() => UniTask.ToCoroutine(async () =>
        {
            byte[] bytes = { 4, 2, 7 };
            string version = Save(RawManifest(bytes));
            string hash = ContentHash.Compute(bytes);
            ResourceManager manager = new ResourceManager(new ResourceConfig(directory, source), storage);
            await manager.StartAsync();
            UniTaskCompletionSource gate = new UniTaskCompletionSource();
            source.respond = async (name, offset, receiver, token) =>
            {
                await gate.Task.AttachExternalCancellation(token);
                if (source.calls.Count == 1)
                {
                    throw new InvalidOperationException("Unavailable provider");
                }
                return Send(receiver, bytes);
            };
            UniTask<Exception> first = CaptureAsync(manager.DownloadAsync(version, SingleFile));
            UniTask<Exception> second = CaptureAsync(manager.DownloadAsync(version, SingleFile));
            gate.TrySetResult();
            StringAssert.Contains(hash, (await first).Message);
            StringAssert.Contains(hash, (await second).Message);
            Assert.AreEqual(1, source.calls.Count);

            gate = new UniTaskCompletionSource();
            using CancellationTokenSource cancellation = new CancellationTokenSource();
            UniTask<ResourceResult> canceled = manager.DownloadAsync(version, SingleFile, cancellationToken: cancellation.Token);
            UniTask<ResourceResult> remaining = manager.DownloadAsync(version, SingleFile);
            cancellation.Cancel();
            gate.TrySetResult();
            Assert.AreEqual(ResourceFailureReason.Canceled, (await canceled).Failure);
            Assert.IsTrue((await remaining).IsSuccess);
            Assert.AreEqual(2, source.calls.Count);
            CollectionAssert.AreEqual(bytes, File.ReadAllBytes(storage.GetLocation(hash)));
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator TheLastCancellationWaitsForTheSourceAndPreservesItsPartialFile() => UniTask.ToCoroutine(async () =>
        {
            byte[] bytes = { 1, 8, 9 };
            string version = Save(RawManifest(bytes));
            ResourceManager manager = new ResourceManager(new ResourceConfig(directory, source), storage);
            await manager.StartAsync();
            UniTaskCompletionSource release = new UniTaskCompletionSource();
            bool hasObservedCancellation = false;
            source.respond = async (name, offset, receiver, token) =>
            {
                receiver.Begin(0);
                receiver.Write(bytes, 0, 1);
                await UniTask.WaitUntil(() => token.IsCancellationRequested || release.Task.Status.IsCompleted());
                hasObservedCancellation = token.IsCancellationRequested;
                await release.Task;
                token.ThrowIfCancellationRequested();
                return ContentSourceResult.TemporaryFailure;
            };
            using CancellationTokenSource cancellation = new CancellationTokenSource();
            UniTask<ResourceResult> pending = manager.DownloadAsync(version, SingleFile, cancellationToken: cancellation.Token);
            await UniTask.WaitUntil(() => source.calls.Count > 0);
            cancellation.Cancel();
            await UniTask.WaitUntil(() => hasObservedCancellation || pending.Status.IsCompleted());
            UniTaskStatus beforeRelease = pending.Status;
            release.TrySetResult();
            Assert.AreEqual(ResourceFailureReason.Canceled, (await pending).Failure);
            Assert.IsTrue(hasObservedCancellation);
            Assert.AreEqual(UniTaskStatus.Pending, beforeRelease);
            Assert.AreEqual(2, manager.GetRequiredBytes(version, SingleFile).Value);
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator BackgroundDeliveryReportsLiveByteCountsAndCompletesOnTheMainThread() => UniTask.ToCoroutine(async () =>
        {
            byte[] bytes = { 4, 3, 2, 1 };
            int main = Thread.CurrentThread.ManagedThreadId;
            int deliveryThread = main;
            int sourceThread = 0;
            List<(long completed, long total)> progress = new List<(long, long)>();
            List<int> callbacks = new List<int>();
            string version = Save(RawManifest(bytes));
            ResourceManager manager = new ResourceManager(new ResourceConfig(directory, source), storage);
            await manager.StartAsync();
            UniTaskCompletionSource release = new UniTaskCompletionSource();
            source.respond = async (name, offset, receiver, token) =>
            {
                sourceThread = Thread.CurrentThread.ManagedThreadId;
                await UniTask.SwitchToThreadPool();
                deliveryThread = Thread.CurrentThread.ManagedThreadId;
                receiver.Begin(0);
                byte[] buffer = { 4, 3 };
                receiver.Write(buffer, 0, 2);
                buffer[0] = 2;
                buffer[1] = 1;
                await release.Task.AttachExternalCancellation(token);
                await UniTask.SwitchToThreadPool();
                receiver.Write(buffer, 0, 2);
                return ContentSourceResult.Completed;
            };

            UniTask<ResourceResult> task = manager.DownloadAsync(version, SingleFile, progress: value =>
            {
                callbacks.Add(Thread.CurrentThread.ManagedThreadId);
                progress.Add((value.CompletedBytes, value.TotalBytes));
                if (value.CompletedBytes == 2)
                {
                    release.TrySetResult();
                }
            });
            ResourceResult result = await task;
            Assert.AreEqual(main, Thread.CurrentThread.ManagedThreadId);
            Assert.IsTrue(result.IsSuccess);
            Assert.AreEqual(main, sourceThread);
            Assert.AreNotEqual(main, deliveryThread);
            CollectionAssert.Contains(progress, (2L, 4L));
            Assert.AreEqual((4L, 4L), progress.Last());
            Assert.IsTrue(callbacks.All(id => id == main));
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator MissingFileStopsOnlyExclusiveWorkAndKeepsCompletedAndPartialFilesForRetry() => UniTask.ToCoroutine(async () =>
        {
            ContentFile finished = RawManifest(1).Files.Values.Single();
            ContentFile partial = RawManifest(2, 3).Files.Values.Single();
            ContentFile missing = RawManifest(4).Files.Values.Single();
            ContentFile shared = RawManifest(5).Files.Values.Single();
            ContentFile[] files = { finished, partial, missing, shared };
            string current = Save(RawManifest(9));
            storage.WriteActivation(current);
            string version = Save(new ContentManifest(files, files.Select((file, index) =>
                new ManifestEntry($"Data/{index}", ContentKind.RawFile, file.Hash))));
            ResourceManager manager = new ResourceManager(new ResourceConfig(directory, source, 4, 2), storage);
            await manager.StartAsync();
            UniTaskCompletionSource release = new UniTaskCompletionSource();
            bool wasCanceled = false;
            source.respond = async (name, offset, receiver, token) =>
            {
                if (name == finished.Hash)
                {
                    return Send(receiver, new byte[] { 1 });
                }
                if (name == missing.Hash)
                {
                    await UniTask.WaitUntil(() => storage.IsLocal(finished.Hash));
                    return ContentSourceResult.FileNotFound;
                }
                if (name == partial.Hash)
                {
                    receiver.Begin(0);
                    receiver.Write(new byte[] { 2 }, 0, 1);
                    await UniTask.WaitUntil(() => token.IsCancellationRequested);
                    wasCanceled = true;
                    token.ThrowIfCancellationRequested();
                }
                await release.Task.AttachExternalCancellation(token);
                return Send(receiver, new byte[] { 5 });
            };
            DownloadScope scope = new DownloadScope(new[] { "Data/0", "Data/1", "Data/2", "Data/3" });
            UniTask<ResourceResult> all = manager.DownloadAsync(version, scope);
            UniTask<ResourceResult> other = manager.DownloadAsync(version, new DownloadScope(new[] { "Data/3" }));
            ResourceResult result = await all;
            release.TrySetResult();
            Assert.IsTrue((await other).IsSuccess);
            Assert.AreEqual(ResourceFailureReason.DownloadFailed, result.Failure);
            Assert.IsTrue(wasCanceled);
            Assert.IsTrue(storage.IsLocal(finished.Hash));
            Assert.AreEqual(1, storage.GetPartialLength(partial.Hash));
            Assert.AreEqual(2, manager.GetRequiredBytes(version, scope).Value);
            Assert.AreEqual(current, manager.CurrentVersionId);
            CollectionAssert.AreEquivalent(files.Select(file => file.Hash), source.calls.Select(call => call.name));
            source.respond = (name, offset, receiver, token) => UniTask.FromResult(Send(receiver,
                name == missing.Hash ? new byte[] { 4 } : new byte[] { 2, 3 }, offset));
            Assert.IsTrue((await manager.DownloadAsync(version, scope)).IsSuccess);
            Assert.AreEqual(6, source.calls.Count);
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator AFailureInOneProgressCallbackDoesNotStopAnotherWaiter() => UniTask.ToCoroutine(async () =>
        {
            string version = Save(RawManifest(2, 3));
            ResourceManager manager = new ResourceManager(new ResourceConfig(directory, source), storage);
            await manager.StartAsync();
            UniTaskCompletionSource release = new UniTaskCompletionSource();
            source.respond = async (name, offset, receiver, token) =>
            {
                await release.Task.AttachExternalCancellation(token);
                return Send(receiver, new byte[] { 2, 3 });
            };
            UniTask<ResourceResult> healthy = manager.DownloadAsync(version, SingleFile);
            Exception failure = new InvalidOperationException("Progress failure");
            UniTask<Exception> failed = CaptureAsync(manager.DownloadAsync(version, SingleFile, progress: _ => throw failure));
            release.TrySetResult();
            Assert.AreSame(failure, await failed);
            Assert.IsTrue((await healthy).IsSuccess);
            Assert.AreEqual(1, source.calls.Count);
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator CancelingDuringDeliveryPreventsAnotherSourceCall() => UniTask.ToCoroutine(async () =>
        {
            string version = Save(RawManifest(7, 8));
            using CancellationTokenSource cancellation = new CancellationTokenSource();
            source.respond = (name, offset, receiver, token) =>
            {
                Send(receiver, new byte[] { 7 });
                cancellation.Cancel();
                return UniTask.FromResult(ContentSourceResult.TemporaryFailure);
            };
            ResourceManager manager = new ResourceManager(new ResourceConfig(directory, source, retryCount: 2), storage);
            await manager.StartAsync();
            ResourceResult result = await manager.DownloadAsync(version, SingleFile, cancellationToken: cancellation.Token);
            Assert.AreEqual(ResourceFailureReason.Canceled, result.Failure);
            Assert.AreEqual(1, source.calls.Count);
            Assert.AreEqual(1, manager.GetRequiredBytes(version, SingleFile).Value);
        });
    }
}

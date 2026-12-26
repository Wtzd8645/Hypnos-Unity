using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Blanketmen.Hypnos.LocalStorage;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests.LocalStorage
{
    [Category("ConstraintCheck")]
    public sealed class GameSaveConstraintTests : StorageTestBase
    {
        private const string Slot = "slot";

        [UnityTest]
        public IEnumerator WriteReachesDiskWhileTheMainThreadIsBusyAndResumesThere() => UniTask.ToCoroutine(async () =>
        {
            int mainThread = Thread.CurrentThread.ManagedThreadId;
            IGameSaveStore saves = new LocalStorageManager(InstanceName).Saves;
            string path = SavePath(Slot);
            byte[] bytes = new byte[1024 * 1024];
            new System.Random(137).NextBytes(bytes);

            UniTask<StoredDataWriteStatus> write = saves.WriteAsync(Slot, bytes);
            UniTaskStatus status = write.Status;
            bool isWritten = SpinWait.SpinUntil(() => File.Exists(path), TimeSpan.FromSeconds(15));
            Assert.That(await write, Is.EqualTo(StoredDataWriteStatus.Done));
            Assert.That(Thread.CurrentThread.ManagedThreadId, Is.EqualTo(mainThread));
            Assert.That(status, Is.EqualTo(UniTaskStatus.Pending));
            Assert.That(isWritten, Is.True);
        });

        [UnityTest]
        public IEnumerator ReadListAndDeleteReachDiskWhileTheMainThreadIsBusy() => UniTask.ToCoroutine(async () =>
        {
            string listName = InstanceName + "-list";
            string deleteName = InstanceName + "-delete";
            string readPath = SavePath(Slot);
            string listPath = SavePath(Slot, TrackDirectory(listName));
            string deletePath = SavePath(Slot, TrackDirectory(deleteName));
            IGameSaveStore reader = new LocalStorageManager(InstanceName).Saves;
            IGameSaveStore lister = new LocalStorageManager(listName).Saves;
            IGameSaveStore deleter = new LocalStorageManager(deleteName).Saves;
            Assert.That(await reader.WriteAsync(Slot, 1), Is.EqualTo(StoredDataWriteStatus.Done));
            Assert.That(await lister.WriteAsync(Slot, 2, 3), Is.EqualTo(StoredDataWriteStatus.Done));
            Assert.That(await deleter.WriteAsync(Slot, 4), Is.EqualTo(StoredDataWriteStatus.Done));
            Assert.That(File.Exists(deletePath), Is.True);

            UniTask<(StoredDataStatus, int)> read = reader.ReadAsync<int>(Slot);
            UniTask<IReadOnlyList<GameSaveEntry<int>>> list = lister.ListAsync<int>();
            UniTask<StoredDataWriteStatus> delete = deleter.DeleteAsync(Slot);
            bool arePending = read.Status == UniTaskStatus.Pending && list.Status == UniTaskStatus.Pending &&
                              delete.Status == UniTaskStatus.Pending;
            bool isDeleted = SpinWait.SpinUntil(() => !File.Exists(deletePath), TimeSpan.FromSeconds(15));
            // Let the other workers finish their small reads without advancing Unity's player loop.
            Thread.Sleep(250);
            File.Delete(readPath);
            File.Delete(listPath);

            StoredDataWriteStatus deleteStatus = await delete;
            (StoredDataStatus, int) result = await read;
            IReadOnlyList<GameSaveEntry<int>> entries = await list;
            Assert.That(arePending, Is.True);
            Assert.That(isDeleted, Is.True, $"Read status: {result.Item1}, list count: {entries.Count}.");
            Assert.That(deleteStatus, Is.EqualTo(StoredDataWriteStatus.Done));
            Assert.That(result, Is.EqualTo((StoredDataStatus.Found, 1)));
            GameSaveEntry<int> entry = entries.Single();
            Assert.That(entry.Name, Is.EqualTo(Slot));
            Assert.That(entry.Status, Is.EqualTo(StoredDataStatus.Found));
            Assert.That(entry.Summary, Is.EqualTo(3));
        });
    }
}
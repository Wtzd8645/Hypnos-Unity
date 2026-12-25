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
    [Category("Behavior")]
    public sealed class GameSaveTests : StorageTestBase
    {
        private const string Slot = "slot";
        private const string OverlongName = "12345678901234567890123456789012345678901234567890123456789012345";

        private static async UniTask<Exception> Failure<T>(UniTask<T> operation)
        {
            try
            {
                await operation;
            }
            catch (Exception error)
            {
                return error;
            }
            throw new AssertionException("Expected the operation to fail.");
        }

        [UnityTest]
        public IEnumerator WritesReplacementsAndDeletionsSurviveReopening() => UniTask.ToCoroutine(async () =>
        {
            IGameSaveStore saves = new LocalStorageManager(InstanceName).Saves;
            Assert.That(await saves.WriteAsync(Slot, "original"), Is.EqualTo(StoredDataWriteStatus.Done));
            saves = new LocalStorageManager(InstanceName).Saves;
            Assert.That(await saves.ReadAsync<string>(Slot), Is.EqualTo((StoredDataStatus.Found, "original")));
            Assert.That(await saves.WriteAsync(Slot, 7), Is.EqualTo(StoredDataWriteStatus.Done));
            saves = new LocalStorageManager(InstanceName).Saves;
            Assert.That(await saves.ReadAsync<string>(Slot), Is.EqualTo((StoredDataStatus.Unreadable, (string)null)));
            Assert.That(await saves.ReadAsync<int>(Slot), Is.EqualTo((StoredDataStatus.Found, 7)));
            Assert.That(await saves.DeleteAsync(Slot), Is.EqualTo(StoredDataWriteStatus.Done));
            saves = new LocalStorageManager(InstanceName).Saves;
            Assert.That(await saves.ReadAsync<int>(Slot), Is.EqualTo((StoredDataStatus.NotFound, 0)));
            Assert.That(await saves.DeleteAsync(Slot), Is.EqualTo(StoredDataWriteStatus.Done));
        });

        [UnityTest]
        public IEnumerator InvalidNamesFailWhenAwaitedAndPreserveExistingSaves(
            [Values(null, "", " ", Slot + "/", "漢", OverlongName)] string name) => UniTask.ToCoroutine(async () =>
        {
            IGameSaveStore saves = new LocalStorageManager(InstanceName).Saves;
            await saves.WriteAsync(Slot, 1, 2);
            Assert.That(await Failure(saves.ReadAsync<int>(name)), Is.TypeOf<ArgumentException>());
            Assert.That(await Failure(saves.WriteAsync(name, 3)), Is.TypeOf<ArgumentException>());
            Assert.That(await Failure(saves.WriteAsync(name, 3, 4)), Is.TypeOf<ArgumentException>());
            Assert.That(await Failure(saves.DeleteAsync(name)), Is.TypeOf<ArgumentException>());
            Assert.That(await saves.ReadAsync<int>(Slot), Is.EqualTo((StoredDataStatus.Found, 1)));
            Assert.That((await saves.ListAsync<int>()).Single().Summary, Is.EqualTo(2));
        });

        [UnityTest]
        public IEnumerator SavesAreIsolatedByInstanceCategoryAndCaseSensitiveName() => UniTask.ToCoroutine(async () =>
        {
            string suffix = InstanceName.PadRight(63, 'Z');
            string[] names = { "A", "a", "CON", ".", "..", "a-_.09".PadRight(64, 'Y') };
            string directory = TrackDirectory("A" + suffix);
            TrackDirectory("a" + suffix);
            LocalStorageManager manager = new LocalStorageManager("A" + suffix);
            IGameSaveStore other = new LocalStorageManager("a" + suffix).Saves;
            manager.Plain.Write("A", 21);
            foreach (string name in names)
                await manager.Saves.WriteAsync(name, name);

            Assert.That(Directory.GetFiles(Path.Combine(directory, "Saves")).Length, Is.EqualTo(names.Length));
            Assert.That(await other.ListAsync<int>(), Is.Empty);
            Assert.That(await other.ReadAsync<string>("A"), Is.EqualTo((StoredDataStatus.NotFound, (string)null)));
            await other.WriteAsync("A", "other");
            await other.DeleteAsync("a");
            Assert.That((await manager.Saves.ListAsync<int>()).Select(entry => entry.Name), Is.EquivalentTo(names));
            foreach (string name in names)
                Assert.That(await manager.Saves.ReadAsync<string>(name), Is.EqualTo((StoredDataStatus.Found, name)));
            Assert.That(manager.Plain.Read("A", out int plain), Is.EqualTo(StoredDataStatus.Found));
            Assert.That(plain, Is.EqualTo(21));
            Assert.That(manager.Protected.Read<string>("A", out _), Is.EqualTo(StoredDataStatus.NotFound));
        });

        [UnityTest]
        public IEnumerator NullValuesLeaveContentsAndSummaryIntact() => UniTask.ToCoroutine(async () =>
        {
            IGameSaveStore saves = new LocalStorageManager(InstanceName).Saves;
            await saves.WriteAsync(Slot, 1, 2);
            Assert.That(await Failure(saves.WriteAsync<string>(Slot, null)), Is.TypeOf<ArgumentNullException>());
            Assert.That(await Failure(saves.WriteAsync<string, int>(Slot, null, 4)), Is.TypeOf<ArgumentNullException>());
            Assert.That(await Failure(saves.WriteAsync<int, string>(Slot, 3, null)), Is.TypeOf<ArgumentNullException>());
            Assert.That(await saves.ReadAsync<int>(Slot), Is.EqualTo((StoredDataStatus.Found, 1)));
            Assert.That((await saves.ListAsync<int>()).Single().Summary, Is.EqualTo(2));
        });

        [UnityTest]
        public IEnumerator InterruptedWritesExposeOnlyCommittedContentsAndSummary(
            [Values] bool hasOriginal, [Values] bool isComplete) => UniTask.ToCoroutine(async () =>
        {
            IGameSaveStore saves = new LocalStorageManager(InstanceName).Saves;
            if (hasOriginal)
                await saves.WriteAsync(Slot, 1, "old");
            await saves.WriteAsync("pending", 2, "pending");
            byte[] bytes = File.ReadAllBytes(SavePath("pending"));
            await saves.DeleteAsync("pending");
            if (!isComplete)
                Array.Resize(ref bytes, bytes.Length / 2);
            string temporary = SavePath(Slot) + ".tmp";
            File.WriteAllBytes(temporary, bytes);

            saves = new LocalStorageManager(InstanceName).Saves;
            if (hasOriginal)
            {
                Assert.That(await saves.ReadAsync<int>(Slot), Is.EqualTo((StoredDataStatus.Found, 1)));
                Assert.That((await saves.ListAsync<string>()).Single().Summary, Is.EqualTo("old"));
            }
            else
            {
                Assert.That(await saves.ReadAsync<int>(Slot), Is.EqualTo((StoredDataStatus.NotFound, 0)));
                Assert.That(await saves.ListAsync<string>(), Is.Empty);
            }

            Assert.That(await saves.WriteAsync(Slot, 3, "new"), Is.EqualTo(StoredDataWriteStatus.Done));
            Assert.That(File.Exists(temporary), Is.False);
            saves = new LocalStorageManager(InstanceName).Saves;
            Assert.That(await saves.ReadAsync<int>(Slot), Is.EqualTo((StoredDataStatus.Found, 3)));
            Assert.That((await saves.ListAsync<string>()).Single().Summary, Is.EqualTo("new"));
            File.WriteAllBytes(temporary, bytes);
            Assert.That(await saves.DeleteAsync(Slot), Is.EqualTo(StoredDataWriteStatus.Done));
            Assert.That(File.Exists(temporary), Is.False);
            Assert.That(await saves.ListAsync<string>(), Is.Empty);
        });

#if UNITY_STANDALONE_LINUX && !UNITY_EDITOR
        [UnityTest]
        public IEnumerator InsufficientSpacePreservesTheSaveAndAllowsRetry() => UniTask.ToCoroutine(async () =>
        {
            IGameSaveStore saves = new LocalStorageManager(InstanceName).Saves;
            Assert.That(await saves.WriteAsync(Slot, 1, "old"), Is.EqualTo(StoredDataWriteStatus.Done));
            string path = SavePath(Slot);
            byte[] original = File.ReadAllBytes(path);
            LinkTemporaryFile(path, "/dev/full");

            Assert.That(await saves.WriteAsync(Slot, 2, "failed"), Is.EqualTo(StoredDataWriteStatus.InsufficientSpace));
            Assert.That(Directory.GetFileSystemEntries(Path.GetDirectoryName(path)), Does.Not.Contain(path + ".tmp"));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(original));
            Assert.That(await saves.ReadAsync<int>(Slot), Is.EqualTo((StoredDataStatus.Found, 1)));
            Assert.That((await saves.ListAsync<string>()).Single().Summary, Is.EqualTo("old"));
            Assert.That(await saves.WriteAsync(Slot, 3, "retry"), Is.EqualTo(StoredDataWriteStatus.Done));
            Assert.That(await saves.ReadAsync<int>(Slot), Is.EqualTo((StoredDataStatus.Found, 3)));
            Assert.That((await saves.ListAsync<string>()).Single().Summary, Is.EqualTo("retry"));
        });
#endif

        [UnityTest]
        public IEnumerator OverwritingWithoutASummaryRemovesThePreviousSummary() => UniTask.ToCoroutine(async () =>
        {
            IGameSaveStore saves = new LocalStorageManager(InstanceName).Saves;
            await saves.WriteAsync(Slot, 1, "old");
            await saves.WriteAsync(Slot, 2);
            Assert.That((await saves.ListAsync<string>()).Single().SummaryStatus, Is.EqualTo(StoredDataStatus.NotFound));
            Assert.That(await saves.ReadAsync<int>(Slot), Is.EqualTo((StoredDataStatus.Found, 2)));
        });

        [UnityTest]
        public IEnumerator CustomFormatCapturesBothValuesAtCallTimeAndRestoresOnMainThread() => UniTask.ToCoroutine(async () =>
        {
            int mainThread = Thread.CurrentThread.ManagedThreadId;
            TestSerializer serializer = new TestSerializer();
            IGameSaveStore saves = new LocalStorageManager(InstanceName, saveSerializer: serializer).Saves;
            byte[] content = { 1 };
            byte[] summary = { 2 };
            UniTask<StoredDataWriteStatus> pending = saves.DeleteAsync(Slot);
            DateTime before = DateTime.UtcNow;
            UniTask<StoredDataWriteStatus> write = saves.WriteAsync(Slot, content, summary);
            DateTime after = DateTime.UtcNow;
            int calls = serializer.threads.Count;
            content[0] = 3;
            summary[0] = 4;

            StoredDataWriteStatus status = await write;
            await pending;
            Assert.That(status, Is.EqualTo(StoredDataWriteStatus.Done));
            Assert.That(calls, Is.EqualTo(2));
            Assert.That((await saves.ReadAsync<byte[]>(Slot)).Value, Is.EqualTo(new byte[] { 1 }));
            Assert.That(Thread.CurrentThread.ManagedThreadId, Is.EqualTo(mainThread));
            GameSaveEntry<byte[]> entry = (await saves.ListAsync<byte[]>()).Single();
            Assert.That(Thread.CurrentThread.ManagedThreadId, Is.EqualTo(mainThread));
            Assert.That(entry.Summary, Is.EqualTo(new byte[] { 2 }));
            Assert.That(entry.WrittenAtUtc.Value, Is.InRange(before, after));
            Assert.That(serializer.threads, Is.EqualTo(new[] { mainThread, mainThread, mainThread, mainThread }));
        });

        [UnityTest]
        public IEnumerator SwitchingFormatsRetainsDefaultSavesAndRequiresTheSerializerForCustomData() => UniTask.ToCoroutine(async () =>
        {
            IGameSaveStore saves = new LocalStorageManager(InstanceName).Saves;
            await saves.WriteAsync(Slot, 1, 2);
            TestSerializer serializer = new TestSerializer();
            saves = new LocalStorageManager(InstanceName, saveSerializer: serializer).Saves;
            Assert.That(await saves.ReadAsync<int>(Slot), Is.EqualTo((StoredDataStatus.Found, 1)));
            Assert.That((await saves.ListAsync<int>()).Single().Summary, Is.EqualTo(2));
            Assert.That(serializer.threads, Is.Empty);
            await saves.WriteAsync(Slot, new byte[] { 3 }, new byte[] { 4 });

            saves = new LocalStorageManager(InstanceName).Saves;
            Assert.That(await saves.ReadAsync<byte[]>(Slot), Is.EqualTo((StoredDataStatus.Unreadable, (byte[])null)));
            GameSaveEntry<byte[]> entry = (await saves.ListAsync<byte[]>()).Single();
            Assert.That(entry.Status, Is.EqualTo(StoredDataStatus.Found));
            Assert.That(entry.WrittenAtUtc, Is.Not.Null);
            Assert.That(entry.SummaryStatus, Is.EqualTo(StoredDataStatus.Unreadable));
        });

        [UnityTest]
        public IEnumerator CustomFormatFailuresDistinguishUnreadableDataFromExceptions() => UniTask.ToCoroutine(async () =>
        {
            TestSerializer serializer = new TestSerializer();
            IGameSaveStore saves = new LocalStorageManager(InstanceName, saveSerializer: serializer).Saves;
            await saves.WriteAsync(Slot, new byte[] { 1 }, new byte[] { 2 });
            serializer.shouldWriteNull = true;
            Assert.That(await Failure(saves.WriteAsync(Slot, new byte[] { 3 })), Is.TypeOf<InvalidOperationException>());
            serializer.shouldWriteNull = false;
            serializer.writeError = new InvalidDataException();
            Assert.That(await Failure(saves.WriteAsync(Slot, new byte[] { 3 })), Is.SameAs(serializer.writeError));
            serializer.readError = new InvalidDataException();
            Assert.That(await saves.ReadAsync<byte[]>(Slot), Is.EqualTo((StoredDataStatus.Unreadable, (byte[])null)));
            Assert.That((await saves.ListAsync<byte[]>()).Single().SummaryStatus, Is.EqualTo(StoredDataStatus.Unreadable));
            serializer.readError = new IOException();
            Assert.That(await Failure(saves.ReadAsync<byte[]>(Slot)), Is.SameAs(serializer.readError));
            Assert.That(await Failure(saves.ListAsync<byte[]>()), Is.SameAs(serializer.readError));
            serializer.readError = null;
            serializer.shouldReadNull = true;
            Assert.That(await saves.ReadAsync<byte[]>(Slot), Is.EqualTo((StoredDataStatus.Unreadable, (byte[])null)));
            serializer.shouldReadNull = false;
            Assert.That((await saves.ReadAsync<byte[]>(Slot)).Value, Is.EqualTo(new byte[] { 1 }));
            Assert.That((await saves.ListAsync<byte[]>()).Single().Summary, Is.EqualTo(new byte[] { 2 }));
        });

        [UnityTest]
        public IEnumerator DamagedSavesRemainUnchangedUntilReplacedOrDeleted(
            [Values("hash", "summary", "truncated", "empty")] string damage) => UniTask.ToCoroutine(async () =>
        {
            IGameSaveStore saves = new LocalStorageManager(InstanceName).Saves;
            await saves.WriteAsync(Slot, 1, 2);
            await saves.WriteAsync("other", 2);
            string path = SavePath(Slot);
            byte[] bytes = File.ReadAllBytes(path);
            switch (damage)
            {
                case "summary": bytes[3 + sizeof(long) + 2 * sizeof(int)] ^= 1; break;
                case "hash": bytes[bytes.Length - 1] ^= 1; break;
                case "truncated": Array.Resize(ref bytes, bytes.Length / 2); break;
                case "empty": bytes = Array.Empty<byte>(); break;
            }
            File.WriteAllBytes(path, bytes);

            Assert.That(await saves.ReadAsync<int>(Slot), Is.EqualTo((StoredDataStatus.Unreadable, 0)));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(bytes));
            Assert.That(await saves.ReadAsync<int>("other"), Is.EqualTo((StoredDataStatus.Found, 2)));
            Assert.That(await saves.WriteAsync(Slot, 3), Is.EqualTo(StoredDataWriteStatus.Done));
            Assert.That(await saves.ReadAsync<int>(Slot), Is.EqualTo((StoredDataStatus.Found, 3)));
            File.WriteAllBytes(path, bytes);
            Assert.That(await saves.DeleteAsync(Slot), Is.EqualTo(StoredDataWriteStatus.Done));
            Assert.That(await saves.ReadAsync<int>(Slot), Is.EqualTo((StoredDataStatus.NotFound, 0)));
        });

        [UnityTest]
        public IEnumerator QueuedOperationsStayInOrderAcrossFileFailures() => UniTask.ToCoroutine(async () =>
        {
            int mainThread = Thread.CurrentThread.ManagedThreadId;
            IGameSaveStore saves = new LocalStorageManager(InstanceName).Saves;
            await saves.WriteAsync("blocked", 10);
            Directory.CreateDirectory(SavePath("blocked") + ".tmp");

            UniTask<StoredDataWriteStatus> first = saves.WriteAsync(Slot, 1);
            UniTask<(StoredDataStatus, int)> read = saves.ReadAsync<int>(Slot);
            UniTask<StoredDataWriteStatus> failed = saves.WriteAsync("blocked", 20);
            UniTask<StoredDataWriteStatus> second = saves.WriteAsync(Slot, 2);
            UniTask<(StoredDataStatus, int)> replaced = saves.ReadAsync<int>(Slot);
            UniTask<StoredDataWriteStatus> delete = saves.DeleteAsync(Slot);

            StoredDataWriteStatus deleteStatus = await delete;
            int deleteThread = Thread.CurrentThread.ManagedThreadId;
            StoredDataWriteStatus firstStatus = await first;
            (StoredDataStatus, int) original = await read;
            Exception error = await Failure(failed);
            StoredDataWriteStatus secondStatus = await second;
            (StoredDataStatus, int) replacement = await replaced;

            Assert.That(firstStatus, Is.EqualTo(StoredDataWriteStatus.Done));
            Assert.That(original, Is.EqualTo((StoredDataStatus.Found, 1)));
            Assert.That(error, Is.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());
            Assert.That(secondStatus, Is.EqualTo(StoredDataWriteStatus.Done));
            Assert.That(replacement, Is.EqualTo((StoredDataStatus.Found, 2)));
            Assert.That(deleteStatus, Is.EqualTo(StoredDataWriteStatus.Done));
            Assert.That(deleteThread, Is.EqualTo(mainThread));
            Assert.That(await saves.ReadAsync<int>(Slot), Is.EqualTo((StoredDataStatus.NotFound, 0)));
            Assert.That(await saves.ReadAsync<int>("blocked"), Is.EqualTo((StoredDataStatus.Found, 10)));
            Assert.That(await Failure(saves.DeleteAsync("blocked")), Is.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());
            Assert.That(Thread.CurrentThread.ManagedThreadId, Is.EqualTo(mainThread));
            Assert.That(await saves.ReadAsync<int>("blocked"), Is.EqualTo((StoredDataStatus.Found, 10)));
        });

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
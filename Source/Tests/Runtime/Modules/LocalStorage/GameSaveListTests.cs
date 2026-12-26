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
    public sealed class GameSaveListTests : StorageTestBase
    {
        private sealed class FixedTimeSource : IDeviceTimeSource
        {
            public DateTime UtcNow { get; } = new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc);
        }

        private readonly FixedTimeSource source = new FixedTimeSource();

        [TearDown]
        public void DetachTimeSource()
        {
            DeviceTime.DetachSource(source);
        }

        [UnityTest]
        public IEnumerator SavesWithAndWithoutSummariesListTheDeviceTimeAtWriteRequest() => UniTask.ToCoroutine(async () =>
        {
            IGameSaveStore saves = new LocalStorageManager(InstanceName).Saves;
            DeviceTime.AttachSource(source);
            await saves.WriteAsync("plain", 1);
            await saves.WriteAsync("complete", 2, "chapter");
            DeviceTime.DetachSource(source);

            IReadOnlyList<GameSaveEntry<string>> entries = await saves.ListAsync<string>();
            Assert.That(entries.Select(entry => entry.WrittenAtUtc),
                Is.EquivalentTo(new[] { source.UtcNow, source.UtcNow }));
        });

        [UnityTest]
        public IEnumerator EmptyStoreAndUnrecognizedFilesProduceAnEmptyList() => UniTask.ToCoroutine(async () =>
        {
            IGameSaveStore saves = new LocalStorageManager(InstanceName).Saves;
            Assert.That(await saves.ListAsync<int>(), Is.Empty);
            await saves.WriteAsync("slot", 1, 2);
            string path = SavePath("slot");
            File.Copy(path, path + ".tmp");
            string directory = Path.GetDirectoryName(path);
            File.Copy(path, Path.Combine(directory, "2e"));
            File.Copy(path, Path.Combine(directory, "414"));
            File.Copy(path, Path.Combine(directory, new string('4', 130)));
            File.Move(path, Path.Combine(directory, "2F"));
            Assert.That(await saves.ListAsync<int>(), Is.Empty);
        });

        [UnityTest]
        public IEnumerator EachEntryReportsFileIntegritySeparatelyFromSummaryAvailability() => UniTask.ToCoroutine(async () =>
        {
            IGameSaveStore saves = new LocalStorageManager(InstanceName).Saves;
            DateTime before = DateTime.UtcNow;
            await saves.WriteAsync("complete", 1, "chapter");
            await saves.WriteAsync("absent", 2);
            await saves.WriteAsync("mismatch", 3, 4);
            await saves.WriteAsync("damaged", 5, "chapter");
            DateTime after = DateTime.UtcNow;
            string path = SavePath("damaged");
            byte[] bytes = File.ReadAllBytes(path);
            // Only corrupt the last byte of the compressed content before the SHA-256 digest.
            bytes[bytes.Length - 32 - 1] ^= 1;
            File.WriteAllBytes(path, bytes);

            Dictionary<string, GameSaveEntry<string>> entries =
                (await saves.ListAsync<string>()).ToDictionary(entry => entry.Name);
            Assert.That(entries.Keys, Is.EquivalentTo(new[] { "complete", "absent", "mismatch", "damaged" }));
            foreach (string name in new[] { "complete", "absent", "mismatch" })
            {
                Assert.That(entries[name].Status, Is.EqualTo(StoredDataStatus.Found));
                Assert.That(entries[name].WrittenAtUtc.Value.Kind, Is.EqualTo(DateTimeKind.Utc));
                Assert.That(entries[name].WrittenAtUtc.Value, Is.InRange(before, after));
            }
            Assert.That(entries["complete"].SummaryStatus, Is.EqualTo(StoredDataStatus.Found));
            Assert.That(entries["complete"].Summary, Is.EqualTo("chapter"));
            Assert.That(entries["absent"].SummaryStatus, Is.EqualTo(StoredDataStatus.NotFound));
            Assert.That(entries["mismatch"].SummaryStatus, Is.EqualTo(StoredDataStatus.Unreadable));
            Assert.That(entries["damaged"].Status, Is.EqualTo(StoredDataStatus.Unreadable));
            Assert.That(entries["damaged"].WrittenAtUtc, Is.Null);
            Assert.That(entries["damaged"].SummaryStatus, Is.EqualTo(StoredDataStatus.Unreadable));
            Assert.That(await saves.ReadAsync<int>("damaged"), Is.EqualTo((StoredDataStatus.Unreadable, 0)));
        });

        [UnityTest]
        public IEnumerator IncompatibleDefaultSummariesDoNotHideCustomSummaries() => UniTask.ToCoroutine(async () =>
        {
            IGameSaveStore saves = new LocalStorageManager(InstanceName).Saves;
            await saves.WriteAsync("old", 1, 2);
            DateTime? writtenAtUtc = (await saves.ListAsync<int>()).Single().WrittenAtUtc;

            saves = new LocalStorageManager(InstanceName, saveSerializer: new TestSerializer()).Saves;
            await saves.WriteAsync("new", 3, 4.5m);

            Dictionary<string, GameSaveEntry<decimal>> entries =
                (await saves.ListAsync<decimal>()).ToDictionary(entry => entry.Name);
            Assert.That(entries["old"].Status, Is.EqualTo(StoredDataStatus.Found));
            Assert.That(entries["old"].WrittenAtUtc, Is.EqualTo(writtenAtUtc));
            Assert.That(entries["old"].SummaryStatus, Is.EqualTo(StoredDataStatus.Unreadable));
            Assert.That(entries["new"].Status, Is.EqualTo(StoredDataStatus.Found));
            Assert.That(entries["new"].SummaryStatus, Is.EqualTo(StoredDataStatus.Found));
            Assert.That(entries["new"].Summary, Is.EqualTo(4.5m));
        });

        [UnityTest]
        public IEnumerator FileReadErrorsFailTheEntireListOnTheMainThread() => UniTask.ToCoroutine(async () =>
        {
            int mainThread = Thread.CurrentThread.ManagedThreadId;
            IGameSaveStore saves = new LocalStorageManager(InstanceName).Saves;
            await saves.WriteAsync("valid", 1);
            Directory.CreateDirectory(SavePath("blocked"));

            try
            {
                await saves.ListAsync<int>();
                Assert.Fail("The list omitted a save with a read error.");
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                Assert.That(Thread.CurrentThread.ManagedThreadId, Is.EqualTo(mainThread));
            }
        });

        [UnityTest]
        public IEnumerator ListReflectsOnlyWritesAndDeletesRequestedBeforeIt() => UniTask.ToCoroutine(async () =>
        {
            IGameSaveStore saves = new LocalStorageManager(InstanceName).Saves;
            await saves.WriteAsync("old", 1);
            UniTask<StoredDataWriteStatus> remove = saves.DeleteAsync("old");
            UniTask<StoredDataWriteStatus> first = saves.WriteAsync("slot", 2, "before");
            UniTask<IReadOnlyList<GameSaveEntry<string>>> list = saves.ListAsync<string>();
            UniTask<StoredDataWriteStatus> second = saves.WriteAsync("slot", 3, "after");
            UniTask<StoredDataWriteStatus> delete = saves.DeleteAsync("slot");

            await delete;
            await second;
            GameSaveEntry<string> entry = (await list).Single();
            await first;
            await remove;
            Assert.That(entry.Name, Is.EqualTo("slot"));
            Assert.That(entry.Summary, Is.EqualTo("before"));
            Assert.That(await saves.ListAsync<string>(), Is.Empty);
        });
    }
}